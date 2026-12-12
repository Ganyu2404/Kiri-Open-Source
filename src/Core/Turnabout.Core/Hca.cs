// Reads HCA sounds (CriWare). FFmpeg, a sound and video tool, does the unsqueezing.

// HCA en C#: formato y tablas tomados de FFmpeg (libavcodec/hcadec.c, libavcodec/hca_data.h y
// libavformat/hca.c). Copyright (c) los autores de FFmpeg; hca.c: Copyright (c) 2020 Paul B Mahol.
// El codificador es de Kiri.
//
// SPDX-License-Identifier: LGPL-2.1-or-later
// Este archivo se puede redistribuir y modificar según la GNU Lesser General Public License, versión 2.1 o
// (a tu elección) cualquier versión posterior (licenses/LGPL-2.1.txt), y como parte de Kiri según la GPL-3.0
// (LICENSE). Se distribuye SIN NINGUNA GARANTÍA.

using System;
using System.Diagnostics;
using System.IO;

namespace Turnabout.Core;

public sealed class Hca : IAudioClip
{
	public byte[] Raw { get; }

	public int Channels { get; }

	public int Rate { get; }

	public bool Loops { get; }

	public double Seconds { get; }

	public HcaEncoder.Header Head { get; }

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 32 || d[0] != 'H' || d[1] != 'C' || d[2] != 'A' || d[3] != 0)
		{
			return false;
		}
		int hs = (d[6] << 8) | d[7];
		if (hs < 24 || hs > d.Length || d[8] != 'f' || d[9] != 'm' || d[10] != 't' || d[11] != 0)
		{
			return false;
		}
		int i = d.Slice(8, hs - 8).IndexOf("ciph"u8);
		return i < 0 || (8 + i + 6 <= d.Length && d[8 + i + 4] == 0 && d[8 + i + 5] == 0);
	}

	public Hca(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un audio HCA sin cifrar"));
		}
		Raw = d;
		Channels = d[12];
		Rate = (d[13] << 16) | (d[14] << 8) | d[15];
		Head = HcaEncoder.ReadHeader(d);
		Seconds = Head.Playable / (double)Math.Max(1, Rate);
		int hs = (d[6] << 8) | d[7];
		Loops = d.AsSpan(8, hs - 8).IndexOf("loop"u8) >= 0;
	}

	public short[][] Decode()
	{
		string ff = Video.FindFfmpeg() ?? throw new InvalidOperationException(Tr.T("No encuentro FFmpeg. Instálalo con: winget install ffmpeg"));
		string tmp = Path.Combine(Path.GetTempPath(), "kiri_hca_" + Guid.NewGuid().ToString("N").Substring(0, 8));
		Directory.CreateDirectory(tmp);
		try
		{
			File.WriteAllBytes(Path.Combine(tmp, "in.hca"), Raw);
			ProcessStartInfo psi = new ProcessStartInfo(ff, $"-v error -y -i in.hca -f s16le -ac {Channels} out.raw") { WorkingDirectory = tmp, RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
			using (Process p = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg"))
			{
				string err = p.StandardError.ReadToEnd();
				p.StandardOutput.ReadToEnd();
				p.WaitForExit();
				if (p.ExitCode != 0)
				{
					throw new InvalidDataException(Tr.T("Este FFmpeg no sabe decodificar HCA: ") + err.Trim());
				}
			}
			byte[] raw = File.ReadAllBytes(Path.Combine(tmp, "out.raw"));
			// Cut off the silence added at the start and the filling at the end. The game does not play them.
			int all = raw.Length / 2 / Channels, skip = Math.Min(Head.Delay, all), n = Math.Max(0, Math.Min(all - skip, Head.Playable));
			short[][] pcm = new short[Channels][];
			for (int c = 0; c < Channels; c++)
			{
				pcm[c] = new short[n];
			}
			for (int i = 0; i < n; i++)
			{
				for (int c = 0; c < Channels; c++)
				{
					pcm[c][i] = BitConverter.ToInt16(raw, ((skip + i) * Channels + c) * 2);
				}
			}
			return pcm;
		}
		finally
		{
			try
			{
				Directory.Delete(tmp, recursive: true);
			}
			catch (IOException)
			{
			}
		}
	}

	public byte[] Rebuild(short[][] pcm)
	{
		return HcaEncoder.Encode(Raw, pcm);
	}
}
