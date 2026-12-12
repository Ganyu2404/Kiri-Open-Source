// Runs the offline translator and talks to it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;

namespace Turnabout.Core;

public sealed class LlmCrashedException : InvalidOperationException
{
	public bool UsedGpu { get; }

	public LlmCrashedException(string message, bool usedGpu)
		: base(message)
	{
		UsedGpu = usedGpu;
	}
}

public sealed class LlmServer : IDisposable
{
	public sealed record Message(string Role, string Content);

	private static readonly object startGate = new object();

	private static LlmServer? shared;

	public readonly string Model;

	public readonly string Exe;

	private readonly Process proc;

	private readonly HttpClient http;

	private readonly string baseUrl;

	private readonly StringBuilder log = new StringBuilder();

	private readonly Timer? idle;

	private DateTime lastUse = DateTime.UtcNow;

	private bool disposed;

	public string Device { get; private set; } = "procesador";

	public int Slots { get; private set; } = 1;

	public bool UsesGpu { get; private set; }

	public static int IdleMinutes { get; set; } = 10;

	public string? LastRaw { get; private set; }

	public static LlmServer Get(string model, Progress? p, CancellationToken ct)
	{
		lock (startGate)
		{
			LlmServer llmServer = shared;
			if (llmServer != null && !llmServer.disposed && llmServer.Model == model && !llmServer.proc.HasExited)
			{
				llmServer.lastUse = DateTime.UtcNow;
				return llmServer;
			}
			shared?.Dispose();
			shared = new LlmServer(model, p, ct);
			return shared;
		}
	}

	public static void StopShared()
	{
		lock (startGate)
		{
			shared?.Dispose();
			shared = null;
		}
	}

	private LlmServer(string model, Progress? p, CancellationToken ct)
	{
		Exe = Llm.FindExe() ?? throw new InvalidOperationException(Tr.T("llama.cpp no está instalado."));
		if (!File.Exists(model))
		{
			throw new FileNotFoundException(Tr.T("No encuentro el modelo de traducción: ") + model);
		}
		Model = model;
		int value = FreePort();
		baseUrl = $"http://127.0.0.1:{value}";
		List<string> list = new List<string>
		{
			"-m",
			Path.GetFullPath(model),
			"--host",
			"127.0.0.1",
			"--port",
			value.ToString(),
			"--no-webui",
			"--jinja",
			"--reasoning",
			"off",
			"--reasoning-budget",
			"0",
			"-t",
			Math.Clamp(Environment.ProcessorCount / 2, 1, 16).ToString()
		};
		(string, string, int)? tuple = ((Llm.Gpu == "off") ? (((string, string, int)?)null) : Llm.BestDevice(Exe));
		if (tuple.HasValue)
		{
			(string, string, int) valueOrDefault = tuple.GetValueOrDefault();
			list.AddRange(new List<string>(new string[2] { "--device", valueOrDefault.Item1 }));
			Device = Tr.F("{0} ({1:F0} GB)", valueOrDefault.Item2, (double)valueOrDefault.Item3 / 1024.0);
		}
		else
		{
			list.AddRange(new List<string>(new string[4] { "--device", "none", "-ngl", "0" }));
		}
		UsesGpu = tuple.HasValue;
		Slots = ((!tuple.HasValue) ? 1 : Llm.LanesFor(model, Exe));
		list.AddRange(new List<string>(new string[4]
		{
			"-np",
			Slots.ToString(),
			"-c",
			Math.Max(8192, 6144 * Slots).ToString()
		}));
		ProcessStartInfo processStartInfo = new ProcessStartInfo(Exe)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardError = true,
			RedirectStandardOutput = true,
			WorkingDirectory = Path.GetDirectoryName(Exe)
		};
		foreach (string item in list)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		p?.Invoke(0.0, Tr.T("Cargando el modelo de traducción en ") + (tuple.HasValue ? Tr.T("la tarjeta gráfica") : Tr.T("el procesador")));
		proc = Process.Start(processStartInfo) ?? throw new InvalidOperationException(Tr.T("No se pudo iniciar llama-server."));
		KillWithApp.Add(proc);
		proc.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
		{
			if (e.Data != null)
			{
				lock (log)
				{
					if (log.Length > 20000)
					{
						log.Remove(0, 10000);
					}
					log.AppendLine(e.Data);
				}
			}
		};
		proc.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
		{
			if (e.Data != null)
			{
				lock (log)
				{
					log.AppendLine(e.Data);
				}
			}
		};
		proc.BeginErrorReadLine();
		proc.BeginOutputReadLine();
		http = Llm.Http(TimeSpan.FromMinutes(10L));
		DateTime utcNow = DateTime.UtcNow;
		try
		{
			while (true)
			{
				ct.ThrowIfCancellationRequested();
				if (proc.HasExited)
				{
					throw new InvalidOperationException(Tr.T("llama.cpp se ha cerrado al cargar el modelo: ") + LastLog());
				}
				try
				{
					using HttpResponseMessage httpResponseMessage = http.GetAsync(baseUrl + "/health", ct).GetAwaiter().GetResult();
					if (httpResponseMessage.StatusCode == HttpStatusCode.OK)
					{
						break;
					}
				}
				catch (HttpRequestException)
				{
				}
				if (DateTime.UtcNow - utcNow > TimeSpan.FromMinutes(5L))
				{
					throw new TimeoutException(Tr.T("El modelo tarda demasiado en cargar: ") + LastLog());
				}
				p?.Invoke(Math.Min(0.9, (DateTime.UtcNow - utcNow).TotalSeconds / 40.0), Tr.T("Cargando el modelo de traducción"));
				Thread.Sleep(400);
			}
		}
		catch
		{
			Dispose();
			throw;
		}
		idle = new Timer((object? _) =>
		{
			if (DateTime.UtcNow - lastUse > TimeSpan.FromMinutes(IdleMinutes))
			{
				lock (startGate)
				{
					if (shared == this)
					{
						shared = null;
					}
					Dispose();
				}
			}
		}, null, TimeSpan.FromMinutes(1L), TimeSpan.FromMinutes(1L));
	}

	private string LastLog()
	{
		lock (log)
		{
			return string.Join(" ", log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(3)).Trim();
		}
	}

	private static int FreePort()
	{
		TcpListener tcpListener = new TcpListener(IPAddress.Loopback, 0);
		tcpListener.Start();
		int port = ((IPEndPoint)tcpListener.LocalEndpoint).Port;
		tcpListener.Stop();
		return port;
	}

	public string Chat(IReadOnlyList<Message> messages, int maxTokens, CancellationToken ct, JsonObject? schema = null, double temperature = 0.2)
	{
		lastUse = DateTime.UtcNow;
		JsonObject jsonObject = new JsonObject
		{
			["messages"] = new JsonArray(((IEnumerable<Message>)messages).Select((Func<Message, JsonNode>)((Message m) => new JsonObject
			{
				["role"] = m.Role,
				["content"] = m.Content
			})).ToArray()),
			["temperature"] = temperature,
			["top_p"] = 0.9,
			["max_tokens"] = maxTokens,
			["cache_prompt"] = true,
			["stream"] = false
		};
		if (schema != null)
		{
			jsonObject["response_format"] = new JsonObject
			{
				["type"] = "json_schema",
				["json_schema"] = new JsonObject
				{
					["name"] = "answer",
					["schema"] = schema
				}
			};
		}
		using StringContent content = new StringContent(jsonObject.ToJsonString(), Encoding.UTF8, "application/json");
		HttpResponseMessage result;
		try
		{
			result = http.PostAsync(baseUrl + "/v1/chat/completions", content, ct).GetAwaiter().GetResult();
		}
		catch (HttpRequestException ex)
		{
			if (proc.HasExited)
			{
				throw new LlmCrashedException(Tr.T("llama.cpp no responde: ") + LastLog(), UsesGpu);
			}
			throw new InvalidOperationException(Tr.T("llama.cpp no responde: ") + ex.Message);
		}
		using (result)
		{
			string result2 = result.Content.ReadAsStringAsync(ct).GetAwaiter().GetResult();
			if (!result.IsSuccessStatusCode)
			{
				throw new InvalidOperationException(Tr.F("llama.cpp devolvió un error ({0}): {1}", (int)result.StatusCode, result2.Substring(0, Math.Min(300, result2.Length))));
			}
			lastUse = DateTime.UtcNow;
			JsonNode jsonNode = JsonNode.Parse(result2)?["choices"]?[0];
			string text = jsonNode?["message"]?["content"]?.GetValue<string>() ?? "";
			LastRaw = result2;
			if (text.Trim().Length == 0)
			{
				text = jsonNode?["message"]?["reasoning_content"]?.GetValue<string>() ?? "";
			}
			return Regex.Replace(text, "<\\|channel\\>.*?<channel\\|>|<think>.*?</think>", "", RegexOptions.Singleline).Trim();
		}
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}
		disposed = true;
		idle?.Dispose();
		try
		{
			if (!proc.HasExited)
			{
				proc.Kill(entireProcessTree: true);
			}
		}
		catch
		{
		}
		proc.Dispose();
		http?.Dispose();
	}
}
