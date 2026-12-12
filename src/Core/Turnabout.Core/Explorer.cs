// Looks at every file of a game and guesses what it is and if it has text.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class Explorer
{
	public enum Kind
	{
		Text,
		Image,
		Audio,
		Video,
		Other
	}

	public const string Editable = "editable";

	public const string Known = "known";

	public const string Archive = "container";

	public const string Unknown = "unknown";

	public const string Dense = "packed-unknown";

	public const string Empty = "empty";

	public const string Model = "model";

	public const string Data = "data";

	public const string Understood = "understood";

	private const int MaxDepth = 6;

	private const int MaxScan = 16777216;

	private static readonly (string Old, string? Name, string Status)[] Changed = new (string, string, string)[11]
	{
		(Tr.T("BCFNT · fuente (solo"), Tr.T("BCFNT · fuente (se edita en Fuentes)"), "editable"),
		(Tr.T("BFFNT · fuente (solo"), Tr.T("BFFNT · fuente (se edita en Fuentes)"), "editable"),
		(Tr.T("GFD · fuente de Capcom"), Tr.T("GFD · fuente de Capcom (se edita en Fuentes)"), "editable"),
		(Tr.T("Fuente de Level-5"), Tr.T("Fuente de Level-5 (en Fuentes solo se ven sus letras)"), "understood"),
		(Tr.T("Texto plano"), null, "understood"),
		(Tr.T("XBB de datos"), null, "understood"),
		(Tr.T("SMDH · icono"), Tr.T("SMDH · icono y título"), "understood"),
		(Tr.T("DMR · textos de tri-Ace con letras propias"), Tr.T("DMR · mensajes de tri-Ace (con su propia fuente)"), "editable"),
		("BCSEQ", null, "data"),
		("BCWSD", null, "data"),
		("BCBNK", null, "data")
	};

	private static readonly (string Magic, string Name, string Status)[] Magics = new (string, string, string)[111]
	{
		("MsgStdBn", Tr.T("MSBT · textos"), "editable"),
		("GMD\0", Tr.T("GMD · textos de Capcom"), "editable"),
		("XSCR", Tr.T("XSCR · textos de Level-5"), "editable"),
		("TEX\0", Tr.T("TEX · imagen de Capcom"), "editable"),
		("IMGC", Tr.T("IMGC · imagen de Level-5"), "editable"),
		("CSTM", Tr.T("BCSTM · audio"), "editable"),
		("MADP", Tr.T("MCA · audio de Capcom"), "editable"),
		("ARC\0", Tr.T("ARC de MT Framework"), "container"),
		("SARC", "SARC", "container"),
		("NARC", "NARC", "container"),
		("CTPK", Tr.T("CTPK · paquete de texturas"), "container"),
		("XFSA", Tr.T("XFSA (.fa) de Level-5"), "container"),
		("ARC0", Tr.T("ARC0 (.fa) de Level-5"), "container"),
		("ZAR\u0001", Tr.T("ZAR de Grezzo (Zelda)"), "container"),
		("GAR\u0002", Tr.T("GAR de Grezzo (Zelda)"), "container"),
		("GAR\u0005", Tr.T("GAR de Grezzo (Zelda)"), "container"),
		("ctxb", Tr.T("ctxb · texturas de Grezzo"), "container"),
		("STEX", Tr.T("STEX · imagen de Atlus"), "container"),
		("XBB\u0001", Tr.T("XBB de Square Enix"), "container"),
		("ATBC", Tr.T("ATBC (.bam) de Atlus"), "container"),
		("FBIN", Tr.T("FBIN de Atlus"), "container"),
		("GMSG", Tr.T("GMSG · textos de Grezzo (Zelda)"), "editable"),
		("XPCK", Tr.T("XPCK de Level-5"), "container"),
		("CFNT", Tr.T("BCFNT · fuente (solo se lee qué letras tiene)"), "known"),
		("FFNT", Tr.T("BFFNT · fuente (solo se lee qué letras tiene)"), "known"),
		("FNTC01", Tr.T("Fuente de Level-5 (solo se lee qué letras tiene)"), "known"),
		("BCH\0", Tr.T("BCH · modelo o textura 3D (sus texturas se editan)"), "container"),
		("CGFX", Tr.T("BCRES/CGFX · modelo 3D (sus texturas se editan)"), "container"),
		("CLYT", Tr.T("BCLYT · diseño de pantalla"), "known"),
		("FLYT", Tr.T("BFLYT · diseño de pantalla"), "known"),
		("CLAN", Tr.T("BCLAN · animación de pantalla"), "known"),
		("FLAN", Tr.T("BFLAN · animación de pantalla"), "known"),
		("CSAR", Tr.T("BCSAR · banco de sonidos (voces y efectos)"), "editable"),
		("CWAR", Tr.T("BCWAR · banco de sonidos (se editan sus clips)"), "container"),
		("CWAV", Tr.T("BCWAV · sonido"), "editable"),
		("CBNK", Tr.T("BCBNK · instrumentos"), "data"),
		("CSEQ", Tr.T("BCSEQ · secuencia musical"), "data"),
		("CWSD", Tr.T("BCWSD · sonidos"), "data"),
		("CGRP", Tr.T("BCGRP · grupo de sonidos"), "container"),
		("darc", Tr.T("DARC · contenedor de Nintendo"), "container"),
		("DARC", Tr.T("DARC de DS · contenedor (no soportado)"), "known"),
		(Tr.T("CPK "), Tr.T("CPK de CriWare (se abre desde el proyecto)"), "known"),
		("CRAG", Tr.T("GARC · contenedor de Pokémon"), "container"),
		("MsgPrjBn", Tr.T("MSBP · ajustes de mensajes"), "known"),
		("MsgFlwBn", Tr.T("MSBF · flujo de mensajes"), "known"),
		("CRO0", Tr.T("CRO · código del juego"), "known"),
		("CRR0", Tr.T("CRR · lista de código"), "known"),
		("SMDH", Tr.T("SMDH · icono"), "known"),
		("XQ32", Tr.T("XQ32 · guion de eventos de Level-5"), "known"),
		("XFSP", Tr.T("XFSP · efectos de Level-5"), "known"),
		(".ans", Tr.T("ANS · animación de Capcom"), "model"),
		("mcol", "Colisiones", "data"),
		("mpak", Tr.T("mpak · paquete de sonidos de tri-Ace"), "container"),
		("DVLB", Tr.T("DVLB · shader de la GPU"), "data"),
		("mrph", Tr.T("mrph · deformaciones de un modelo 3D"), "model"),
		("BCH", Tr.T("BCH · modelo o textura 3D"), "known"),
		("RIFF", Tr.T("RIFF (WAV/AVI)"), "known"),
		("OggS", "Ogg", "known"),
		("\u0089PNG", "PNG", "known"),
		("MThd", "MIDI", "known"),
		(Tr.T("DDS "), Tr.T("DDS · textura"), "known"),
		("CTXI", Tr.T("Textura (de CTPK o de un modelo 3D)"), "editable"),
		("ARCV", Tr.T("ARCV de Level-5"), "container"),
		("B123", Tr.T("B123 (.fa) de Level-5"), "container"),
		("ztex", Tr.T("ZTEX · imágenes de Level-5"), "container"),
		(Tr.T(" FIA"), Tr.T("AIF · imagen de Level-5"), "editable"),
		("datapack", Tr.T("ZDP (datapack) de Spike Chunsoft"), "container"),
		("CPS.", Tr.T("SPC de Spike Chunsoft"), "container"),
		("\0cte", Tr.T("CTE · imagen de Spike Chunsoft"), "editable"),
		("PACK", Tr.T("PACK de Square Enix o Konami"), "container"),
		("PACA", Tr.T("PACK de Square Enix"), "container"),
		("PAPA", Tr.T("PAPA · textos de Marvelous (Story of Seasons)"), "editable"),
		("HPIH", Tr.T("HPI · índice de un HPB de Atlus"), "known"),
		("GFD\0", Tr.T("GFD · fuente de Capcom (se le pueden añadir letras)"), "known"),
		("RTFP", Tr.T("BFP de VBlank"), "container"),
		("Filename", Tr.T("PCK de Sting"), "container"),
		("FBRC", Tr.T("FAB de Headstrong"), "container"),
		("DGKP", Tr.T("DGKP de Arc System Works"), "container"),
		("FPAC", Tr.T("FPAC de Arc System Works"), "container"),
		("TBAF", Tr.T("TARC de Konami"), "container"),
		("P@CK", Tr.T("P@CK de tri-Ace"), "container"),
		("CDAR", Tr.T("CDAR de Koei Tecmo"), "container"),
		("GT1G", Tr.T("G1T · imágenes de Koei Tecmo"), "container"),
		("3DS-LZ", Tr.T("3DS-LZ de Bandai Namco"), "container"),
		("#AMB", Tr.T("#AMB de Bandai Namco"), "container"),
		("ENDILTLE", Tr.T("APK de Bandai Namco"), "container"),
		("jARC", Tr.T("jARC de Ganbarion"), "container"),
		("jCMP", Tr.T("jCMP de Ganbarion"), "container"),
		("TOTX", Tr.T("TOTX · imagen de Bandai Namco"), "container"),
		("MTXT", Tr.T("MTXT · imagen de MercurySteam"), "container"),
		("MESGbmg1", Tr.T("BMG · textos de Nintendo"), "editable"),
		("MSGD", Tr.T("MDT · textos de Square Enix"), "editable"),
		("jMSG", Tr.T("jMSG · textos"), "editable"),
		("lmd", Tr.T("LMD · textos"), "editable"),
		("SMAS", Tr.T("SMAS · textos"), "editable"),
		("GSAM", Tr.T("MES · textos de Arc System Works"), "editable"),
		("#MSG", Tr.T("#MSG · textos de Sega"), "editable"),
		(Tr.T("Texture "), Tr.T("TEX · imagen de Sting"), "editable"),
		("RTEX", Tr.T("RTEX · imagen de FurYu"), "editable"),
		("IMG0", Tr.T("IMG0 · imagen"), "editable"),
		("picaRg", Tr.T("picaRg · imagen"), "editable"),
		("XETM", Tr.T("XETM · imagen de Bandai Namco"), "editable"),
		("jIMG", Tr.T("jIMG · imagen de Ganbarion"), "editable"),
		(Tr.T("CTX 10 "), Tr.T("CTX · imagen de Kadokawa"), "editable"),
		("SCMF", Tr.T("SCMF · guion de eventos con textos y diálogos (Bandai Namco)"), "editable"),
		("S14S", Tr.T("S14S · voz Siren14 (ITU-T G.722.1 Anexo C) de Bandai Namco: se oye, se exporta y se reemplaza"), "editable"),
		("FN7C", Tr.T("FN7C · fuente de Bandai Namco (se edita en Fuentes)"), "editable"),
		("IMDL", Tr.T("IMDL · modelo 3D de Bandai Namco (sin textos)"), "model"),
		("IMTN", Tr.T("IMTN · movimiento de un modelo de Bandai Namco (sin textos)"), "model"),
		("IANM", Tr.T("IANM · animación de Bandai Namco (sin textos)"), "model"),
		("IEFD", Tr.T("IEFD · efecto de Bandai Namco (sin textos)"), "data")
	};

	private static readonly Regex MsgFolder = new Regex("^(msg|msgs|message|messages|mes|mess|text|texts|txt|string|strings|str|lang|language|languages|locale|localize|localized|loc)$", RegexOptions.IgnoreCase);

	public static string Label(string status)
	{
		return status switch
		{
			"editable" => Tr.T("Se puede editar en la app"), 
			"known" => Tr.T("Reconocido, pero no editable"), 
			"understood" => Tr.T("La app lo entiende, pero no hay opción para editarlo"), 
			"container" => Tr.T("Contenedor (la app lo abre)"), 
			"model" => Tr.T("Modelo 3D / animación (nada que traducir)"), 
			"data" => Tr.T("Datos del juego (nada que traducir)"), 
			"packed-unknown" => Tr.T("Comprimido o cifrado (método desconocido)"), 
			"empty" => Tr.T("Vacío"), 
			_ => "Desconocido", 
		};
	}

	public static Kind KindOf(ExploreItem i)
	{
		if (i.Texts > 0)
		{
			return Kind.Text;
		}
		string text = i.Format.ToLowerInvariant();
		if (text.StartsWith("dmr · mensajes"))
		{
			return Kind.Text;
		}
		bool flag;
		switch (i.Status)
		{
		case "model":
		case "data":
		case "empty":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag || text.StartsWith("bcres") || text.StartsWith("bch") || text.Contains("fuente") || text.Contains("diseño") || text.Contains("animación") || text.StartsWith("bcwsd") || text.StartsWith("bcseq") || text.StartsWith("bcbnk"))
		{
			return Kind.Other;
		}
		if (text.Contains("texto") || text.Contains("mensaje"))
		{
			return Kind.Text;
		}
		if (text.Contains("sd3") || text.Contains("imagen") || text.Contains("textura") || text.Contains("sprite") || text.StartsWith("ctpk") || text.Contains("bclim"))
		{
			return Kind.Image;
		}
		if (text.Contains("vídeo"))
		{
			return Kind.Video;
		}
		if (text.Contains("audio") || text.Contains("sonido") || text.StartsWith("bcwav") || text.StartsWith("bcwar") || text.StartsWith("bcstm") || text.StartsWith("mca"))
		{
			return Kind.Audio;
		}
		return Kind.Other;
	}

	public static bool Pending(ExploreItem i)
	{
		bool flag = KindOf(i) != Kind.Other;
		if (flag)
		{
			bool flag2;
			switch (i.Status)
			{
			case "known":
			case "understood":
			case "unknown":
			case "packed-unknown":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		return flag;
	}

	public static string? Section(ExploreItem i)
	{
		bool flag = i.Format.Contains("fuente", StringComparison.OrdinalIgnoreCase) && KindOf(i) != Kind.Text;
		if (flag)
		{
			string status = i.Status;
			bool flag2 = ((status == "editable" || status == "understood") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return "Fuentes";
		}
		if (i.Status != "editable")
		{
			return null;
		}
		return KindOf(i) switch
		{
			Kind.Text => "Textos", 
			Kind.Image => Tr.T("Imágenes"), 
			Kind.Audio => "Audio", 
			Kind.Video => Tr.T("Vídeo"), 
			_ => (i.Format.Contains("textura", StringComparison.OrdinalIgnoreCase) || i.Format.Contains("imagen", StringComparison.OrdinalIgnoreCase)) ? Tr.T("Imágenes") : null, 
		};
	}

	private static (string Format, string Status) Upgrade(string fmt, string st)
	{
		(string, string, string)[] changed = Changed;
		for (int i = 0; i < changed.Length; i++)
		{
			(string, string, string) tuple = changed[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			string item3 = tuple.Item3;
			bool flag = fmt.StartsWith(item, StringComparison.Ordinal);
			if (flag)
			{
				bool flag2 = ((st == "known" || st == "understood") ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				return (Format: item2 ?? fmt, Status: item3);
			}
		}
		return (Format: fmt, Status: st);
	}

	public static ExploreReport? Upgrade(ExploreReport? r)
	{
		if (r == null || r.V == 4)
		{
			return r;
		}
		int v = r.V;
		bool flag = (uint)(v - 2) <= 1u;
		if (!flag || r.Seconds <= 0.0)
		{
			return null;
		}
		r.Items = r.Items.Select((ExploreItem i) =>
		{
			var (text, text2) = Upgrade(i.Format, i.Status);
			return (!(text != i.Format) && !(text2 != i.Status)) ? i : i with
			{
				Format = text,
				Status = text2
			};
		}).ToList();
		r.V = 4;
		return r;
	}

	public static bool IsAcb(byte[] d)
	{
		if (d.Length < 64 || d[0] != 64 || d[1] != 85 || d[2] != 84 || d[3] != 70)
		{
			return false;
		}
		ReadOnlySpan<byte> head = d.AsSpan(0, Math.Min(d.Length, 1 << 20));
		return head.IndexOf("AcbVersion"u8) >= 0 || head.IndexOf("AcfVersion"u8) >= 0 || head.IndexOf("CueName"u8) >= 0 || head.IndexOf("Waveform"u8) >= 0;
	}

	public static bool KonamiWrapped(byte[] d, out byte[] inner, out int type)
	{
		inner = null;
		type = 0;
		if (d.Length <= 40 || d[0] != 0 || d[2] != 1 || d[3] != 0)
		{
			return false;
		}
		type = d[1];
		long comp = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(4));
		long real = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(8));
		if (comp + 32 > d.Length + 16 || real > 536870912L || (d.AsSpan(12, 20).IndexOfAnyExcept((byte)0) >= 0))
		{
			return false;
		}
		try
		{
			if (d[0x20] == 0x78 && (d[0x21] == 0xDA || d[0x21] == 0x9C || d[0x21] == 0x01 || d[0x21] == 0x5E))
			{
				using ZLibStream z = new ZLibStream(new MemoryStream(d, 0x20, d.Length - 0x20), CompressionMode.Decompress);
				MemoryStream ms = new MemoryStream();
				z.CopyTo(ms);
				inner = ms.ToArray();
				return inner.Length == real;
			}
			if (comp == real && real + 32 <= d.Length)
			{
				inner = d.AsSpan(32, (int)real).ToArray();
				return true;
			}
		}
		catch (Exception)
		{
		}
		return false;
	}

	private static bool LooksTextual(byte[] d)
	{
		if (d.Length > 16777216)
		{
			return false;
		}
		FoundTexts f = TextScan.Find(d);
		return f != null && f.Strings.Count >= 3;
	}

	public static (string Format, string Status) Identify(byte[] d, string id = "")
	{
		if (d.Length == 0)
		{
			return (Format: Tr.T("Vacío"), Status: "empty");
		}
		if (d.Length >= 4 && d[0] == 72 && d[1] == 67 && d[2] == 65 && d[3] == 0)
		{
			return Hca.Is(d) ? (Format: Tr.T("HCA · audio de CriWare: se oye, se exporta y se reemplaza"), Status: "editable") : (Format: Tr.T("HCA · audio de CriWare cifrado (sin textos)"), Status: "data");
		}
		if (d.Length >= 4 && d[0] == 67 && d[1] == 82 && d[2] == 73 && d[3] == 68)
		{
			try
			{
				var info = new Usm(d).Describe();
				string what = Tr.F("CRID/USM · vídeo de CriWare {0} {1}x{2}, {3:0.0} s", info.VideoCodecName, info.Width, info.Height, info.Seconds)
							  + (info.AudioCodec >= 0 ? " · " + info.AudioCodecName : "") + (info.Alpha ? Tr.T(" · con transparencia") : "");
				return UsmVideo.CannotEncode(info, newSound: false) == null
					? (Format: what + Tr.T(" (se ve, se subtitula y se reemplaza en Vídeo)"), Status: "editable")
					: (Format: what + Tr.T(" (se ve y se exporta en Vídeo; no se puede volver a codificar)"), Status: "data");
			}
			catch (Exception) { return (Format: Tr.T("CRID/USM · vídeo de CriWare (sin textos)"), Status: "data"); }
		}
		if (ZMsgPack.Is(d))
		{
			return (Format: Tr.T("Paquete de mensajes UTF-8 con zlib (tablas id/offset)"), Status: "editable");
		}
		if (Sd3.Is(d))
		{
			return (Format: Tr.T("Texturas SD3 de Konami: se ven, se exportan y se reemplazan en Imágenes"), Status: "editable");
		}
		if (KonamiWrapped(d, out byte[] inner, out int wrapType))
		{
			if (KonamiRes.TryOpen(d) != null && !LooksTextual(inner))
			{
				return (Format: Tr.T("Texturas SD3 de Konami: se ven, se exportan y se reemplazan en Imágenes"), Status: "editable");
			}
			(string innerFormat, string innerStatus) = Identify(inner, id);
			if (innerStatus != "unknown" && innerStatus != "packed-unknown" && innerStatus != "empty")
			{
				return (Format: Tr.F("{0} (dentro de un envoltorio de 32 bytes con zlib; Kiri no lo abre aún)", innerFormat), Status: "data");
			}
			if (!LooksTextual(inner))
			{
				return (Format: Tr.F("Datos con envoltorio de 32 bytes y zlib (tipo {0}: gráficos, modelos o tablas; sin textos)", wrapType), Status: "data");
			}
		}
		else if (d.Length > 64 && d[0] == 0 && (d[1] == 2 || d[1] == 6) && d[2] == 0 && d[3] == 0 && !LooksTextual(d))
		{
			return KonamiRes.TryOpen(d) != null
				? (Format: Tr.T("Texturas SD3 de Konami: se ven, se exportan y se reemplazan en Imágenes"), Status: "editable")
				: (Format: Tr.T("Paquete de recursos con subentradas zlib (texturas, modelos; sin textos)"), Status: "data");
		}
		if (d.Length >= 5 && d[0] == 0x1B && d[1] == 76 && d[2] == 117 && d[3] == 97 && (d[4] == 0x51 || d[4] == 0x52))
		{
			return LuaStrings.Is(d) ? (Format: Tr.T("Lua compilado · textos de los scripts"), Status: "editable") : (Format: Tr.T("Lua compilado (sin textos)"), Status: "data");
		}
		if (IsAcb(d))
		{
			return (Format: Tr.T("ACB · tabla de sonidos de CriWare (nombres de sonidos, sin textos)"), Status: "data");
		}
		if (d.Length <= Rules.RuleEngine.MaxBytes && Rules.RuleStore.Describe(d, id) is string ruleName)
		{
			return (Format: Tr.F("Regla de formato (textos): {0}", ruleName), Status: "editable");
		}
		if (TriAceDmr.Is(d))
		{
			if (!TriAceDmr.Readable(d))
			{
				return (Format: Tr.T("DMR · textos de tri-Ace con letras propias sin identificar (créditos)"), Status: "understood");
			}
			return (Format: Tr.T("DMR · mensajes de tri-Ace (con su propia fuente)"), Status: "editable");
		}
		(string, string, string)[] magics = Magics;
		for (int i = 0; i < magics.Length; i++)
		{
			var (m, text, text2) = magics[i];
			if (d.Length >= m.Length && Enumerable.Range(0, m.Length).All((int num) => d[num] == (byte)m[num]))
			{
				if (!(text2 == "container") || !Yaz0.Is(d))
				{
					return Upgrade(text, text2);
				}
				return (Format: Tr.T("Yaz0 + ") + text, Status: text2);
			}
		}
		if (Yaz0.Is(d) && Container.Looks(d))
		{
			return (Format: "Yaz0", Status: "container");
		}
		if (Clim.Is(d))
		{
			return (Format: Tr.T("BCLIM/BFLIM · imagen"), Status: "editable");
		}
		if (Spr3.Is(d))
		{
			return (Format: Tr.T("SPR3 · hoja de sprites de Atlus"), Status: "container");
		}
		if (U8.Is(d))
		{
			return (Format: Tr.T("U8 de Nintendo (Wii)"), Status: "container");
		}
		if (PcSb.Is(d))
		{
			return (Format: Tr.T("PC/SB de Nintendo"), Status: "container");
		}
		if (X3.Is(d))
		{
			return (Format: Tr.T("X3 de Koei Tecmo"), Status: "container");
		}
		if (Tmx.Is(d))
		{
			return (Format: Tr.T("TMX · imagen de Atlus"), Status: "editable");
		}
		if (NonaryMain.Is(d))
		{
			return (Format: Tr.T("Archivo principal de The Nonary Games (cifrado)"), Status: "container");
		}
		if (Container.Named(id))
		{
			Container container = Container.OpenNamed(id, d);
			if (container != null)
			{
				return (Format: container.Kind switch
				{
					"l5-pck" => Tr.T("PCK de Level-5"), 
					"pkg" => Tr.T("PKG de MercurySteam (Metroid)"), 
					"dq-dat" => Tr.T("DAT de Dragon Quest (cifrado)"), 
					"dpk" => Tr.T("DPK de Square Enix"), 
					"fl-bin" => Tr.T("Archivo de recursos de Fantasy Life"), 
					"skb" => Tr.T("SKB de Tamsoft"), 
					"nlp" => Tr.T("NLP de Konami"), 
					"vap" => Tr.T("VAP de Inti Creates"), 
					"inti-fnt" => Tr.T("FNT de Inti Creates"), 
					"inti-dat" => Tr.T("DAT de Inti Creates (IrLz)"), 
					"enc" => Tr.T("ENC de Kadokawa"), 
					"cattle-pack" => Tr.T("Paquete de Metal Max 4"), 
					"namco-bin" => Tr.T("BIN de Bandai Namco"), 
					"sango-bin" => Tr.T("BIN de Yo-kai Watch Sangokushi"), 
					"bn-table" => Tr.T("PCK/DAT de Bandai Namco (tabla de archivos)"), 
					_ => container.Kind, 
				}, Status: "container");
			}
		}
		if (Msbt.Is(d))
		{
			return (Format: Tr.T("MSBT · textos"), Status: "editable");
		}
		if (PokeText.Is(d))
		{
			return (Format: Tr.T("Texto de Pokémon"), Status: "editable");
		}
		if (T2b.Is(d))
		{
			return (Format: Tr.T("T2B (.cfg.bin) · tabla con textos de Level-5"), Status: "editable");
		}
		if (Qm.Is(d))
		{
			return (Format: Tr.T("QM · textos de Grezzo (Zelda)"), Status: "editable");
		}
		if (Mbm.Is(d))
		{
			return (Format: Tr.T("MBM · textos de Atlus"), Status: "editable");
		}
		if (id.EndsWith(".tbl", StringComparison.OrdinalIgnoreCase) && AtlusTbl.Is(d))
		{
			return (Format: Tr.T("TBL · tabla de nombres de Atlus"), Status: "editable");
		}
		if (AtlusMsg.Is(d))
		{
			return (Format: (d[8] == 70) ? Tr.T("BF · script de Atlus con mensajes") : Tr.T("BMD · mensajes de Atlus"), Status: "editable");
		}
		if (DqMsg.Is(d) && id.Contains("/Message/", StringComparison.OrdinalIgnoreCase))
		{
			return (Format: Tr.T("Textos de Dragon Quest"), Status: "editable");
		}
		if (id.EndsWith(".moflex", StringComparison.OrdinalIgnoreCase))
		{
			return (Format: Tr.T("MOFLEX · vídeo"), Status: "editable");
		}
		if (LooksPlainText(d))
		{
			return (Format: Tr.T("Texto plano (XML, HTML, CSV…)"), Status: "understood");
		}
		return (Format: "", Status: "unknown");
	}

	private static bool LooksPlainText(byte[] d)
	{
		int num = Math.Min(d.Length, 4096);
		int num2 = 0;
		if (num < 8)
		{
			return false;
		}
		int[] array = new int[256];
		for (int i = 0; i < num; i++)
		{
			byte b = d[i];
			if (b == 0)
			{
				return false;
			}
			bool flag = b >= 32;
			if (!flag)
			{
				bool flag2 = (((uint)(b - 9) <= 1u || b == 13) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				num2++;
			}
			array[b]++;
		}
		if (num2 * 100 >= num * 98)
		{
			return array.Max() * 2 < num;
		}
		return false;
	}

	private static bool Stray(FoundTexts f, byte[] d)
	{
		if (f.Strings.Count <= 8 && f.Strings.All((FoundString s) => s.Bytes <= 16))
		{
			if (d.Length < 65536)
			{
				return LooksData(d);
			}
			return true;
		}
		return false;
	}

	private static bool LooksData(byte[] d)
	{
		if (d.Length < 8 || d.Length > 2097152)
		{
			return false;
		}
		int num = Math.Min(d.Length / 4, 16384);
		int num2 = 0;
		for (int i = 0; i < num; i++)
		{
			uint num3 = BitConverter.ToUInt32(d, i * 4);
			float num4 = BitConverter.UInt32BitsToSingle(num3);
			if (num3 >= 65536 && num3 != uint.MaxValue)
			{
				if (!float.IsFinite(num4))
				{
					continue;
				}
				float num5 = Math.Abs(num4);
				if (!(num5 >= 0.0001f) || !(num5 <= 1000000f))
				{
					continue;
				}
			}
			num2++;
		}
		return num2 * 100 >= num * 70;
	}

	private static double Entropy(byte[] d)
	{
		int[] array = new int[256];
		int num = Math.Min(d.Length, 65536);
		for (int i = 0; i < num; i++)
		{
			array[d[i]]++;
		}
		double num2 = 0.0;
		int[] array2 = array;
		foreach (int num3 in array2)
		{
			if (num3 > 0)
			{
				double num4 = (double)num3 / (double)num;
				num2 -= num4 * Math.Log2(num4);
			}
		}
		return num2;
	}

	private static string Magic(byte[] d)
	{
		if (d.Length >= 4)
		{
			return new string((from b in d.Take(4)
				select (char)((b < 32 || b >= 127) ? 183 : b)).ToArray());
		}
		return "";
	}

	public static ExploreReport Survey(IReadOnlyList<string> files, Func<string, byte[]> read, bool texts, Progress? p = null, Func<string, Container?>? open = null, Func<string, long>? size = null, SkipSignal? skip = null)
	{
		ExploreReport r = new ExploreReport
		{
			Built = (double)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0
		};
		HashSet<string> hashSet = files.ToHashSet(StringComparer.Ordinal);
		HashSet<string> paired = new HashSet<string>(StringComparer.Ordinal);
		long[] array = files.Select(Weight).ToArray();
		double total = Math.Max(1L, array.Sum());
		double done = 0.0;
		double current = 1.0;
		Stopwatch clock = Stopwatch.StartNew();
		long lastReport = -1000L;
		for (int i = 0; i < files.Count; i++)
		{
			string text = files[i];
			if (i > 0)
			{
				done += array[i - 1];
			}
			current = array[i];
			if (skip != null)
			{
				skip.Reset();
				skip.Current = Pretty(text);
			}
			Report(0.0, Tr.T("Analizando ") + Pretty(text), force: true);
			if (paired.Contains(text))
			{
				continue;
			}
			try
			{
				Container container = open?.Invoke(text);
				if (container != null)
				{
					using (container as IDisposable)
					{
						Walk(text, container.Kind.ToUpperInvariant() + Tr.T(" · archivo grande leído desde el disco"), container, 0L, 0, null);
					}
					continue;
				}
				byte[] array2 = read(text);
				string inc = CapcomPack.IndexFor(text);
				if (inc == null || !hashSet.Contains(inc))
				{
					goto IL_02aa;
				}
				byte[] array3 = read(inc);
				if (!CapcomPack.Is(array2, array3))
				{
					goto IL_02aa;
				}
				paired.Add(inc);
				r.Items.RemoveAll((ExploreItem x) => x.Id == inc);
				Add(inc, Tr.T("Índice de ") + Path.GetFileName(text), "known", null, array3.Length, 0, Tr.T("Se actualiza solo al cambiar algo de ") + Path.GetFileName(text));
				Walk(text, Tr.T("Paquete de Capcom (pack.dat + pack.inc, LZ11)"), new CapcomPackContainer(new CapcomPack(array2, array3), inc), array2.Length, 0, null);
				continue;
				IL_02aa:
				Visit(text, array2, 0, null);
			}
			catch (OperationCanceledException) when (skip?.Requested ?? false)
			{
				Add(text, "Omitido", "unknown", null, array[i], 0, Tr.T("No analizado del todo: lo omitiste mientras se analizaba"));
			}
			catch (Exception ex2)
			{
				Add(text, "Ilegible", "unknown", null, 0L, 0, ex2.Message);
			}
		}
		if (skip != null)
		{
			skip.Reset();
			skip.Current = null;
		}
		r.Seconds = Math.Round(clock.Elapsed.TotalSeconds, 1);
		p?.Invoke(1.0, Tr.T("Análisis terminado"));
		return r;
		void Add(string id, string fmt, string st, string? packing, long size2, int n = 0, string? note = null)
		{
			r.Items.Add(new ExploreItem(id, fmt, st, packing, size2, n, note));
		}
		void CheckSkip()
		{
			SkipSignal? skipSignal = skip;
			if (skipSignal != null && skipSignal.Requested)
			{
				throw new OperationCanceledException();
			}
		}
		void Report(double inner, string detail, bool force = false)
		{
			if (p != null && (force || clock.ElapsedMilliseconds - lastReport >= 120))
			{
				lastReport = clock.ElapsedMilliseconds;
				p(Math.Min(0.999, (done + current * Math.Clamp(inner, 0.0, 1.0)) / total), detail);
			}
		}
		void Visit(string id, byte[] d, int depth, string? packing)
		{
			CheckSkip();
			var (fmt, text2) = Identify(d, id);
			if (text2 == "container" && depth < 6)
			{
				Container container2;
				try
				{
					container2 = Container.OpenNamed(id, d);
				}
				catch (Exception ex3)
				{
					Add(id, fmt, "unknown", packing, d.Length, 0, Tr.T("No se ha podido abrir: ") + ex3.Message);
					return;
				}
				if (container2 != null)
				{
					Walk(id, fmt, container2, d.Length, depth, packing);
					return;
				}
				if (Cgfx.Is(d))
				{
					Add(id, Tr.T("BCRES/CGFX · modelo, cámara o animación 3D (sin texturas)"), "model", packing, d.Length);
					return;
				}
				if (Bch.Is(d))
				{
					Add(id, Tr.T("BCH · modelo o animación 3D (sin texturas)"), "model", packing, d.Length);
					return;
				}
				if (((ReadOnlySpan<byte>)d.AsSpan()).StartsWith("XBB\u0001"u8))
				{
					Add(id, Tr.T("XBB de datos (tabla con hashes, sin archivos)"), "understood", packing, d.Length);
					return;
				}
				if (((ReadOnlySpan<byte>)d.AsSpan()).StartsWith("mpak"u8))
				{
					Add(id, Tr.T("mpak sin sonidos"), "empty", packing, d.Length);
					return;
				}
				text2 = "unknown";
			}
			if (text2 == "editable" && Messages.Looks(d) && (id.Split('|').Any((string s) => s.StartsWith('@')) || paired.Contains(CapcomPack.IndexFor(id.Split('|')[0]) ?? "")))
			{
				int num = 0;
				try
				{
					num = Messages.Open(d).Sections.Sum((string s) => Gmd.Pages(s).Count());
				}
				catch (Exception)
				{
				}
				if (num > 0)
				{
					r.MessageFiles.Add((id, num));
				}
				Add(id, fmt, text2, packing, d.Length, 0, (num > 0) ? Tr.F("{0} páginas de texto", num) : null);
			}
			else if (text2 != "unknown")
			{
				Add(id, fmt, text2, packing, d.Length);
			}
			else
			{
				if (depth < 6)
				{
					Packed packed = Packed.TryOpen(d);
					if (packed != null)
					{
						Visit(id + "|" + packed.Segment, packed.Get(packed.Segment), depth + 1, packed.Method);
						return;
					}
				}
				if (Rules.RuleEngine.DataLabel(id) is string dataLabel)
				{
					Add(id, dataLabel, "data", packing, d.Length);
					return;
				}
				string text3 = Magic(d);
				string fmt2 = ((text3.Count(char.IsLetterOrDigit) >= 3) ? (Tr.T("Desconocido («") + text3 + "»)") : "Desconocido");
				if (depth < 6)
				{
					Embedded embedded = Embedded.TryOpen(d);
					if (embedded != null)
					{
						byte[] d2 = embedded.Get(embedded.Segment);
						Add(id, fmt2, "container", packing, d.Length, 0, Tr.F("Cabecera desconocida de 0x{0:X} bytes con un {1} dentro", embedded.At, Identify(d2).Format));
						Visit(id + "|" + embedded.Segment, d2, depth + 1, null);
						return;
					}
				}
				if (d.Length >= 512 && Entropy(d) > 7.6)
				{
					Add(id, fmt2, "packed-unknown", packing, d.Length, 0, Tr.T("Parece comprimido o cifrado con un método que la app no conoce"));
				}
				else
				{
					int num2 = 0;
					if (texts && d.Length <= 16777216)
					{
						FoundTexts foundTexts = TextScan.Find(d, (id == "@exefs/code") ? 0x100000 : 0);
						if (foundTexts != null && !Stray(foundTexts, d))
						{
							num2 = foundTexts.Strings.Count;
							r.Texts[id] = foundTexts;
						}
					}
					if (texts && d.Length <= 16777216 && Rules.StructuralTables.Detect(d)?.Confidence == Rules.StructuralTables.Level.Medium)
					{
						Rules.RuleStore.Offer(id, d);
					}
					if (texts && num2 == 0 && (depth > 0 || d.Length <= 2097152) && LooksData(d))
					{
						Add(id, Tr.T("Tabla de datos"), "data", packing, d.Length);
					}
					else if (texts && num2 == 0 && id == "@exefs/code")
					{
						Add(id, Tr.T("Ejecutable del juego (sin textos)"), "data", packing, d.Length);
					}
					else
					{
						if (num2 > 0 && r.Texts.TryGetValue(id, out FoundTexts understood))
						{
							Add(id, (id == "@exefs/code") ? Tr.T("Ejecutable del juego: textos sueltos dentro del código (solo caben en su sitio)") : TextScan.Describe(understood), "editable", packing, d.Length, num2, Tr.F("{0} textos detectados", num2) + Tr.T(" · se editan en Textos › Detectado automáticamente"));
						}
						else
						{
						if (num2 > 0)
							{
								Rules.RuleStore.Offer(id, d);
							}
							Add(id, fmt2, "unknown", packing, d.Length, num2, (num2 > 0) ? Tr.F("{0} textos detectados", num2) : null);
						}
					}
				}
			}
		}
		void Walk(string id, string fmt, Container c, long size2, int depth, string? packing)
		{
			IReadOnlyList<string> paths = c.Paths;
			Add(id, fmt, "container", packing, size2, 0, Tr.F("{0} archivos dentro", paths.Count));
			for (int j = 0; j < paths.Count; j++)
			{
				string text2 = paths[j];
				CheckSkip();
				if (depth == 0)
				{
					Report((double)j / (double)Math.Max(1, paths.Count), Tr.F("Analizando {0} › {1} ({2:N0} / {3:N0})", Pretty(id), text2, j + 1, paths.Count));
				}
				byte[] d;
				try
				{
					d = c.Get(text2);
				}
				catch (Exception ex3)
				{
					Add(id + "|" + text2, "Ilegible", "unknown", null, 0L, 0, ex3.Message);
					continue;
				}
				Visit(id + "|" + text2, d, depth + 1, null);
			}
		}
		long Weight(string rel)
		{
			try
			{
				return Math.Max(1L, size?.Invoke(rel) ?? 1);
			}
			catch (Exception)
			{
				return 1L;
			}
		}
	}

	public static bool MessageFolder(string rel)
	{
		return rel.Split('|')[0].Split('/')[..^1].Any((string s) => MsgFolder.IsMatch(s));
	}

	public static string Pretty(string id)
	{
		if (!(id == "@exefs/code"))
		{
			return string.Join(" › ", from s in id.Split('|')
				where !s.StartsWith('@')
				select s);
		}
		return Tr.T("code.bin (ejecutable del juego)");
	}
}
