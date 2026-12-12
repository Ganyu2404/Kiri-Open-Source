// Remembers your choices, so they are still there next time.
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Turnabout.Core;

namespace TurnaboutStudio.Ui;

public static class Settings
{
	private static Dictionary<string, string>? data;

	private static string FilePath => Folders.SettingsFile;

	private static Dictionary<string, string> Data
	{
		get
		{
			if (data != null)
			{
				return data;
			}
			try
			{
				data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath));
			}
			catch
			{
			}
			return data ?? (data = new Dictionary<string, string>());
		}
	}

	public static string Get(string key, string def)
	{
		if (!Data.TryGetValue(key, out string value))
		{
			return def;
		}
		return value;
	}

	public static void Set(string key, string value)
	{
		Data[key] = value;
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
			File.WriteAllText(FilePath, JsonSerializer.Serialize(Data));
		}
		catch
		{
		}
	}
}
