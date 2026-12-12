// Tests for game sounds. See src\Tools\README.md.
using System.Buffers.Binary;
using Turnabout.Core;

if (args.Length >= 3 && args[0] == "--survey")
{
	Directory.CreateDirectory(args[2]);
	var (rf, tid) = Ctr.OpenRomFs(args[1]);
	using (rf)
	{
		var hcaLoose = rf.Files.Keys.Where(k => k.EndsWith(".hca", StringComparison.OrdinalIgnoreCase)).ToList();
		Console.WriteLine($"{tid}: {rf.Files.Count} archivos, {hcaLoose.Count} .hca sueltos");
		foreach (var cpkPath in rf.Files.Keys.Where(k => k.EndsWith(".cpk", StringComparison.OrdinalIgnoreCase)))
		{
			var local = Path.Combine(args[2], Path.GetFileName(cpkPath));
			if (!File.Exists(local)) File.WriteAllBytes(local, rf.ReadFile(cpkPath));
			using var cpk = new Cpk(local);
			int hca = 0; var kinds = new Dictionary<string, int>();
			string sample = null;
			foreach (var e in cpk.Entries)
			{
				var d = cpk.Get(e.Path);
				string k = d.Length >= 4 ? System.Text.Encoding.ASCII.GetString(d, 0, 4).Replace("\0", "·") : "?";
				if (Hca.Is(d)) { hca++; k = "HCA"; if (sample == null) { sample = e.Path; File.WriteAllBytes(Path.Combine(args[2], "muestra_" + Path.GetFileName(cpkPath) + ".hca"), d); } }
				kinds[k] = kinds.GetValueOrDefault(k) + 1;
			}
			Console.WriteLine($"  {cpkPath}: {cpk.Entries.Count} entradas, {hca} HCA · tipos: {string.Join(", ", kinds.OrderByDescending(x => x.Value).Take(6).Select(x => $"{x.Key}×{x.Value}"))} · p. ej. {sample}");
		}
	}
	return 0;
}
if (args.Length >= 2 && args[0] == "--hca")
{
	foreach (var f in args.Skip(1)) HcaRoundTrip(f, File.ReadAllBytes(f));
	return fails;
}
if (args.Length >= 3 && args[0] == "--project")
{
	ProjectFlow(args[1], args[2]);
	Console.WriteLine(fails == 0 ? "TODO CORRECTO" : $"{fails} FALLOS");
	return fails;
}
if (args.Length >= 3 && args[0] == "--s14s")
{
	S14sChecks(args[1], args[2]);
	Console.WriteLine(fails == 0 ? "TODO CORRECTO" : $"{fails} FALLOS");
	return fails;
}
if (args.Length >= 2 && args[0] == "--acb")
{
	AcbChecks(args[1]);
	Console.WriteLine(fails == 0 ? "TODO CORRECTO" : $"{fails} FALLOS");
	return fails;
}
Console.WriteLine("¿modo?");
return 2;

partial class Program
{
	static int fails;
	static void Check(bool ok, string what) { Console.WriteLine((ok ? "  OK   " : "  FAIL ") + what); if (!ok) fails++; }

	static double Snr(short[] a, short[] b, int skip)
	{
		double s = 0, e = 0; int n = Math.Min(a.Length, b.Length);
		for (int i = skip; i < n; i++) { s += (double)a[i] * a[i]; double d = a[i] - b[i]; e += d * d; }
		return 10 * Math.Log10(Math.Max(s, 1) / Math.Max(e, 1e-9));
	}

	static (bool Ok, string Why) Valid(byte[] d)
	{
		var h = HcaEncoder.ReadHeader(d);
		if (HcaEncoder.Crc16(d.AsSpan(0, h.HeaderSize)) != 0) return (false, "CRC de la cabecera");
		if (d.Length != h.HeaderSize + (long)h.Blocks * h.BlockSize) return (false, $"tamaño {d.Length} ≠ cabecera + {h.Blocks}×{h.BlockSize}");
		for (int b = 0; b < h.Blocks; b++)
		{
			var blk = d.AsSpan(h.HeaderSize + b * h.BlockSize, h.BlockSize);
			if (blk[0] != 0xFF || blk[1] != 0xFF) return (false, $"bloque {b} sin 0xFFFF");
			if (HcaEncoder.Crc16(blk) != 0) return (false, $"CRC del bloque {b}");
		}
		return (true, "");
	}

	static void HcaRoundTrip(string name, byte[] orig)
	{
		var h = HcaEncoder.ReadHeader(orig);
		Console.WriteLine($"{Path.GetFileName(name)}: {h.Channels} canal(es), {h.Rate} Hz, {h.Blocks} bloques de {h.BlockSize} B, {h.TotalBands} bandas{(h.HasLoop ? ", con bucle" : "")}");
		Check(Valid(orig).Ok, "el original es válido para nuestro lector (cabecera, CRC de los bloques)");
		var clip = new Hca(orig);
		var pcm = clip.Decode();
		var sw = System.Diagnostics.Stopwatch.StartNew();
		var enc = clip.Rebuild(pcm);
		double secs = pcm[0].Length / (double)h.Rate;
		var (ok, why) = Valid(enc);
		Check(ok, $"HCA nuevo válido (cabecera, CRC y 0xFFFF en {HcaEncoder.ReadHeader(enc).Blocks} bloques){(ok ? "" : ": " + why)} · codificado en {sw.Elapsed.TotalSeconds:F1} s ({secs / sw.Elapsed.TotalSeconds:F0}× tiempo real)");
		Check(enc.Length == orig.Length, $"mismo tamaño que el original ({enc.Length} / {orig.Length} B)");
		var hn = HcaEncoder.ReadHeader(enc);
		Check(hn.Channels == h.Channels && hn.Rate == h.Rate && hn.BlockSize == h.BlockSize && hn.Blocks == h.Blocks && hn.HasLoop == h.HasLoop, "mismos canales, frecuencia, bloque, nº de bloques y bucle");
		var back = new Hca(enc).Decode();
		var snr = Enumerable.Range(0, h.Channels).Select(c => Snr(pcm[c], back[c], 256)).ToList();
		Check(back[0].Length == pcm[0].Length && snr.All(x => x > 15), $"FFmpeg lo lee igual de largo y parecido: SNR {string.Join(" / ", snr.Select(x => x.ToString("F1") + " dB"))}");
		File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "kiri_hca_" + Path.GetFileNameWithoutExtension(name) + ".hca"), enc);
		var tone = new short[h.Channels][];
		for (int c = 0; c < h.Channels; c++)
		{
			tone[c] = new short[Math.Min(pcm[0].Length, h.Rate * 3)];
			for (int i = 0; i < tone[c].Length; i++) tone[c][i] = (short)(9000 * Math.Sin(2 * Math.PI * (440 + 220 * c) * i / h.Rate));
		}
		var tb = new Hca(clip.Rebuild(tone)).Decode();
		var ts = Enumerable.Range(0, h.Channels).Select(c => Snr(tone[c], tb[c], 256)).ToList();
		Check(ts.All(x => x > 40), $"un tono puro sale casi exacto: SNR {string.Join(" / ", ts.Select(x => x.ToString("F1") + " dB"))}");
	}
}

partial class Program
{
	static short[][] Tone(int ch, int rate, double secs, double f0)
	{
		var o = new short[ch][];
		for (int c = 0; c < ch; c++)
		{
			o[c] = new short[(int)(rate * secs)];
			for (int i = 0; i < o[c].Length; i++) o[c][i] = (short)(8000 * Math.Sin(2 * Math.PI * (f0 + 110 * c) * i / rate) + 3000 * Math.Sin(2 * Math.PI * (f0 * 3.01) * i / rate));
		}
		return o;
	}

	static void Ffmpeg(params string[] a)
	{
		var psi = new System.Diagnostics.ProcessStartInfo(Video.FindFfmpeg()!) { RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
		foreach (var x in a) psi.ArgumentList.Add(x);
		using var p = System.Diagnostics.Process.Start(psi)!; p.StandardError.ReadToEnd(); p.WaitForExit();
	}

	static void ProjectFlow(string game, string work)
	{
		Directory.CreateDirectory(work);
		Project.ProjectsDir = Path.Combine(work, "projects");
		if (Directory.Exists(Project.ProjectsDir)) Directory.Delete(Project.ProjectsDir, true);
		var sw = System.Diagnostics.Stopwatch.StartNew();
		var pj = Project.Create("Audio HCA", game, null);
		var ix = pj.Index!;
		var hcas = new List<(AudioEntry E, Hca C)>();
		foreach (var a in ix.Audio)
		{
			if (hcas.Count >= 40) break;
			try { if (pj.GetClip(a.Id) is Hca h) hcas.Add((a, h)); } catch (Exception) { }
		}
		Console.WriteLine($"{pj.Game}: proyecto en {sw.Elapsed.TotalSeconds:F0} s · {ix.Audio.Count} audios · {hcas.Count} HCA vistos (de los primeros)");
		Check(hcas.Count >= 2, "el proyecto lista audios HCA");
		if (hcas.Count < 2) return;
		var shortOne = hcas.OrderBy(x => x.E.Seconds).First();
		var longOne = hcas.OrderByDescending(x => x.E.Seconds).First(x => x.E.Id != shortOne.E.Id);
		var third = hcas.First(x => x.E.Id != shortOne.E.Id && x.E.Id != longOne.E.Id);
		var t1 = Tone(1, 44100, 2.0, 330);
		var w1 = Path.Combine(work, "prueba.wav"); File.WriteAllBytes(w1, Wav.Write(t1, 44100));
		var mp3 = Path.Combine(work, "prueba.mp3"); Ffmpeg("-v", "error", "-y", "-i", w1, "-b:a", "192k", mp3);
		var (s1, r1, o1) = pj.ImportAudioFile(shortOne.E.Id, mp3);
		Console.WriteLine($"   {shortOne.E.Id} ({shortOne.C.Channels} canal(es), {shortOne.C.Rate} Hz, {o1:F2} s) ← MP3 de 44100 Hz mono: {s1:F2} s, adaptado={r1}");
		Check(pj.AudioModified(shortOne.E.Id) && Math.Abs(s1 - 2.0) < 0.05 && r1, "un MP3 se importa (FFmpeg), se adapta a la frecuencia y canales del original y dura lo que dura el nuevo");
		var t2 = Tone(longOne.C.Channels, longOne.C.Rate, 6.0, 440);
		var w2 = Path.Combine(work, "musica.wav"); File.WriteAllBytes(w2, Wav.Write(t2, longOne.C.Rate));
		var (s2, r2, o2) = pj.ImportAudioFile(longOne.E.Id, w2);
		Check(!r2 && Math.Abs(s2 - 6.0) < 0.01, $"WAV con los mismos parámetros: {s2:F2} s (el original {o2:F1} s), sin adaptar");
		var dec2 = pj.GetClip(longOne.E.Id).Decode();
		var snr2 = Enumerable.Range(0, t2.Length).Select(c => Snr(t2[c], dec2[c], 0)).ToList();
		Check(dec2[0].Length == t2[0].Length && snr2.All(x => x > 30), $"lo guardado se oye como el WAV, sin desfase (el retardo del original se respeta): SNR {string.Join(" / ", snr2.Select(x => x.ToString("F1")))} dB");
		var folder = Path.Combine(work, "lote"); if (Directory.Exists(folder)) Directory.Delete(folder, true); Directory.CreateDirectory(folder);
		var t3 = Tone(third.C.Channels, third.C.Rate, 1.5, 550);
		var w3 = Path.Combine(work, "t3.wav"); File.WriteAllBytes(w3, Wav.Write(t3, third.C.Rate));
		bool ambiguous = ix.Audio.Count(a => string.Equals(Project.AudioFileName(a.Id), Project.AudioFileName(third.E.Id), StringComparison.OrdinalIgnoreCase)) > 1;
		var oggName = (ambiguous ? Project.AudioQualifiedName(third.E.Id) : Project.AudioFileName(third.E.Id)) + ".ogg";
		Ffmpeg("-v", "error", "-y", "-i", w3, Path.Combine(folder, oggName));
		if (ambiguous) File.Copy(Path.Combine(folder, oggName), Path.Combine(folder, Project.AudioFileName(third.E.Id) + ".ogg"));
		File.WriteAllBytes(Path.Combine(folder, "no_existe_en_el_juego.wav"), Wav.Write(t3, third.C.Rate));
		var batch = pj.ImportAudioFolder(folder);
		foreach (var b in batch) Console.WriteLine($"   lote: {Path.GetFileName(b.File)} → {b.Aid ?? "-"}: {b.Result}");
		Check(batch.Count(b => b.Ok) == 1 && batch.Single(b => b.Ok).Aid == third.E.Id && pj.AudioModified(third.E.Id) && batch.Count(b => !b.Ok) == batch.Count - 1,
		      "por lotes: el OGG va a su audio por el nombre" + (ambiguous ? " (con su contenedor delante; el nombre corto repetido se informa)" : "") + "; el que no tiene pareja se informa sin tocar nada");
		sw.Restart();
		var changed = pj.ChangedFiles();
		Console.WriteLine($"   exportación en {sw.Elapsed.TotalSeconds:F0} s: {string.Join(", ", changed.Keys)}");
		foreach (var (e, _) in new[] { shortOne, longOne, third })
		{
			var parts = e.Id.Split('|');
			byte[] inside;
			if (parts.Length == 1) inside = changed[e.Id];
			else
			{
				var d = changed[parts[0]];
				var refPath = Rebuild.RefPath(d);
				string cpkFile = refPath ?? Path.Combine(work, "tmp_" + Path.GetFileName(parts[0]));
				if (refPath == null) File.WriteAllBytes(cpkFile, d);
				using var cpk = new Cpk(cpkFile);
				inside = cpk.Get(parts[1]);
			}
			var (ok, why) = Valid(inside);
			var mine = File.ReadAllBytes(pj.AudioFile(e.Id));
			Check(ok && inside.AsSpan().SequenceEqual(mine), $"{e.Id}: el HCA exportado es el nuevo y es válido{(ok ? "" : ": " + why)}");
			var ff = new Hca(inside).Decode();
			Check(ff[0].Length > 0, $"   FFmpeg lo lee: {ff[0].Length / (double)new Hca(inside).Rate:F2} s");
		}
		var voice = ix.Audio.FirstOrDefault(a => a.Id.EndsWith(".s14s", StringComparison.OrdinalIgnoreCase));
		if (voice != null)
		{
			var tv = Tone(1, 48000, 3.0, 220);
			var wv = Path.Combine(work, "voz.wav"); File.WriteAllBytes(wv, Wav.Write(tv, 48000));
			var mv = Path.Combine(work, "voz.mp3"); Ffmpeg("-v", "error", "-y", "-i", wv, "-b:a", "192k", mv);
			var (sv, rv, ov) = pj.ImportAudioFile(voice.Id, mv);
			Console.WriteLine($"   {voice.Id} ({ov:F2} s) ← MP3 de 48 kHz: {sv:F2} s, adaptado={rv}");
			var exported = pj.ChangedFiles()[voice.Id];
			bool isS = S14s.Is(exported);
			int nf = isS ? BinaryPrimitives.ReadInt32LittleEndian(exported.AsSpan(0x1C)) : 0, goodF = 0;
			var dw = G7221.NewNoiseState();
			for (int i = 0; i < nf; i++) if (G7221.DecodeFrame(Swap16(exported.AsSpan(0x40 + i * 60, 60)), G7221.Mode.Siren14, dw) != null) goodF++;
			Check(isS && nf > 0 && goodF == nf && exported.Length == 0x40 + nf * 60, $"voz S14S exportada: {goodF}/{nf} tramas Siren14 válidas, {exported.Length} B");
			var dv = new S14s(exported).Decode()[0];
			Check(Math.Abs(dv.Length / (double)new S14s(exported).Rate - sv) < 0.05, $"la voz exportada dura lo importado ({dv.Length / (double)new S14s(exported).Rate:F2} s)");
		}
		var sfx = ix.Audio.FirstOrDefault(a => a.Id.Contains(".acb|", StringComparison.OrdinalIgnoreCase) && a.Seconds > 0.3);
		Console.WriteLine($"   efectos en bancos ACB: {ix.Audio.Count(a => a.Id.Contains(".acb|", StringComparison.OrdinalIgnoreCase))}");
		if (sfx != null)
		{
			var c0 = pj.GetClip(sfx.Id);
			var ts = Tone(c0.Channels, c0.Rate, sfx.Seconds * 0.5, 660);
			var wsfx = Path.Combine(work, "efecto.wav"); File.WriteAllBytes(wsfx, Wav.Write(ts, c0.Rate));
			var (se, _, so) = pj.ImportAudioFile(sfx.Id, wsfx);
			var parts = sfx.Id.Split('|');
			var bank = new AcbContainer(pj.ChangedFiles()[parts[0]]);
			var inside = bank.Get(parts[1]);
			var reclip = AudioClips.Open(inside);
			Check(Math.Abs(reclip.Seconds - se) < 0.05 && inside.AsSpan(0, Math.Min(inside.Length, File.ReadAllBytes(pj.AudioFile(sfx.Id)).Length)).SequenceEqual(File.ReadAllBytes(pj.AudioFile(sfx.Id))),
			      $"efecto {sfx.Id} ({so:F2} s) reemplazado por uno de {se:F2} s y exportado dentro de su ACB");
		}
		var re = new Project(pj.Id);
		Check(re.AudioModified(shortOne.E.Id) && re.AudioModified(longOne.E.Id) && re.AudioModified(third.E.Id), "al reabrir el proyecto, los tres audios siguen reemplazados");
	}
}

partial class Program
{
	static byte[] Swap16(ReadOnlySpan<byte> f) { var o = new byte[f.Length]; for (int i = 0; i + 1 < f.Length; i += 2) { o[i] = f[i + 1]; o[i + 1] = f[i]; } return o; }

	static void S14sChecks(string voiceDir, string work)
	{
		Directory.CreateDirectory(work);
		var files = Directory.GetFiles(voiceDir, "*.s14s", SearchOption.AllDirectories);
		var m = G7221.Mode.Siren14;
		long frames = 0, ok = 0; int badFiles = 0;
		var sw = System.Diagnostics.Stopwatch.StartNew();
		foreach (var f in files)
		{
			var d = File.ReadAllBytes(f);
			if (!S14s.Is(d)) { badFiles++; continue; }
			int bpf = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(0x18)), n = (d.Length - 0x40) / bpf;
			var dw = G7221.NewNoiseState();
			for (int i = 0; i < n; i++)
			{
				frames++;
				if (G7221.DecodeFrame(Swap16(d.AsSpan(0x40 + i * bpf, bpf)), m, dw) != null) ok++;
				else Console.WriteLine($"   no cuadra: {Path.GetFileName(f)} trama {i} de {n} · {Convert.ToHexString(d.AsSpan(0x40 + i * bpf, Math.Min(16, bpf)))}…");
			}
		}
		Console.WriteLine($"{files.Length} voces, {frames} tramas en {sw.Elapsed.TotalSeconds:F0} s");
		Check(badFiles == 0 && frames - ok <= frames / 100000, $"las tramas de las voces cuadran como Siren14 (G.722.1 Anexo C): {ok}/{frames}");
		var rng = new Random(7); int rok = 0;
		for (int i = 0; i < 2000; i++) { var b = new byte[60]; rng.NextBytes(b); if (G7221.DecodeFrame(b, m, G7221.NewNoiseState()) != null) rok++; }
		Check(rok < 40, $"control negativo: con bytes al azar solo cuadran {rok}/2000 tramas");
		var path = files.OrderBy(x => x, StringComparer.Ordinal).First();
		var clip = new S14s(File.ReadAllBytes(path));
		var pcm = clip.Decode();
		File.WriteAllBytes(Path.Combine(work, Path.GetFileNameWithoutExtension(path) + ".wav"), Wav.Write(pcm, clip.Rate));
		int peak = pcm[0].Max(x => Math.Abs((int)x));
		Check(pcm[0].Length == (int)Math.Round(clip.Seconds * clip.Rate) && peak > 3000 && peak < 32767, $"{Path.GetFileName(path)}: {clip.Seconds:F2} s a {clip.Rate} Hz, pico {peak} (ni silencio ni saturación)");
		sw.Restart();
		var enc = clip.Rebuild(pcm);
		var re = new S14s(enc);
		int nf = BinaryPrimitives.ReadInt32LittleEndian(enc.AsSpan(0x1C)), good = 0;
		var dw2 = G7221.NewNoiseState();
		for (int i = 0; i < nf; i++)
		{
			try { if (G7221.DecodeFrame(Swap16(enc.AsSpan(0x40 + i * 60, 60)), m, dw2) != null) good++; }
			catch (Exception e) { File.WriteAllBytes(Path.Combine(work, $"trama_mala_{i}.bin"), Swap16(enc.AsSpan(0x40 + i * 60, 60))); Console.WriteLine($"   trama {i}: {e.GetType().Name} {e.StackTrace}"); }
		}
		Check(enc.Length == clip.Raw.Length && good == nf, $"recodificada en {sw.Elapsed.TotalSeconds:F1} s: mismo tamaño ({enc.Length} B) y {good}/{nf} tramas válidas");
		var back = re.Decode();
		double snr = Snr(pcm[0], back[0], 640);
		Check(back[0].Length == pcm[0].Length && snr > 8, $"la voz recodificada se parece a la original: SNR {snr:F1} dB (2.ª generación, con el ruido de relleno del códec)");
		var tone = new short[clip.Rate * 2];
		for (int i = 0; i < tone.Length; i++) tone[i] = (short)(8000 * Math.Sin(2 * Math.PI * 440 * i / clip.Rate) + 3000 * Math.Sin(2 * Math.PI * 1320 * i / clip.Rate));
		var tb = new S14s(clip.Rebuild(new[] { tone })).Decode();
		double ts = Snr(tone, tb[0], 640);
		Check(ts > 15, $"un tono sale bien: SNR {ts:F1} dB");
		File.WriteAllBytes(Path.Combine(work, "tono_recodificado.wav"), Wav.Write(tb, clip.Rate));
	}
}

partial class Program
{
	static void AcbChecks(string folder)
	{
		var files = Directory.GetFiles(folder, "*.acb", SearchOption.AllDirectories);
		int banks = 0, same = 0, waves = 0;
		foreach (var f in files)
		{
			var d = File.ReadAllBytes(f);
			if (!AcbContainer.Is(d)) continue;
			banks++;
			var c = new AcbContainer(d);
			waves += c.Paths.Count;
			if (c.Build().AsSpan().SequenceEqual(d)) same++;
		}
		Check(banks == files.Length && same == banks, $"{banks}/{files.Length} bancos ACB se abren y sin cambios se reconstruyen idénticos ({waves} formas de onda)");
		var first = files.Select(f => (f, c: new AcbContainer(File.ReadAllBytes(f)))).SelectMany(x => x.c.Paths.Select(p => (x.f, p))).First(x => x.p.EndsWith(".bcwav"));
		var bank = new AcbContainer(File.ReadAllBytes(first.f));
		var clip = AudioClips.Open(bank.Get(first.p));
		var shorter = Tone(clip.Channels, clip.Rate, clip.Seconds * 0.5, 500);
		var nw = clip.Rebuild(shorter);
		bank.Set(first.p, nw);
		var rebuilt = bank.Build();
		var again = new AcbContainer(rebuilt);
		var got = AudioClips.Open(again.Get(first.p));
		Check(rebuilt.Length == new FileInfo(first.f).Length && again.Get(first.p).AsSpan(0, nw.Length).SequenceEqual(nw) && Math.Abs(got.Seconds - clip.Seconds * 0.5) < 0.05,
		      $"{Path.GetFileName(first.f)}|{first.p}: un efecto más corto ({got.Seconds:F2} s de {clip.Seconds:F2} s) cabe, el banco mide lo mismo y se relee");
		Check(again.Paths.Where(p => p != first.p).All(p => again.Get(p).AsSpan().SequenceEqual(new AcbContainer(File.ReadAllBytes(first.f)).Get(p))), "los demás efectos del banco quedan intactos");
		string? why = null;
		try { bank.Set(first.p, clip.Rebuild(Tone(clip.Channels, clip.Rate, clip.Seconds * 3, 500))); } catch (InvalidDataException e) { why = e.Message; }
		Check(why != null, "uno más largo se rechaza: " + why);
	}
}
