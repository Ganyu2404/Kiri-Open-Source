// The heart of a translation project: reads the game, keeps your work and exports it.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Turnabout.Core;

public sealed partial class Project
{
	public sealed record ExploreLogText(string Full, string Short, bool Trimmed);

	private sealed record Sample(byte[] Head, int Texts, List<string> Phrases, string? Error);

	private sealed class BcfntFormat : IFontFormat
	{
		public string Name => Tr.T("BCFNT / BFFNT");

		public bool OwnsTexts => false;

		public bool Is(byte[] data)
		{
			return Bcfnt.Is(data);
		}

		public GameFont Describe(Project p, string aid, string indexed, byte[] data, bool changed)
		{
			string format = ((data[0] == 70) ? "BFFNT" : "BCFNT");
			FontEdit f;
			try
			{
				f = new FontEdit(data);
			}
			catch (InvalidDataException ex)
			{
				Bcfnt bcfnt = new Bcfnt(data);
				return new GameFont(aid, p.FontName(aid), format, bcfnt.Chars.Count, "?", MissingOf(bcfnt.Chars), changed, Tr.T("Se pueden leer sus letras pero no editarla: ") + ex.Message, CanAddLetters: false, CanSpace: false, CanReplace: false, 0, 0);
			}
			string kind = FontPainter.Kind(f.Map.Where((KeyValuePair<char, int> m) => Latin(m.Key)).Select((Func<KeyValuePair<char, int>, int>)((KeyValuePair<char, int> m) => f.Width(m.Value).Advance)));
			string text = MissingOf(f.Map.Keys);
			string name = p.FontName(aid);
			int used = f.Used;
			bool modified = changed;
			FontChoice fontChoice = p.FontChoiceOf(aid);
			return new GameFont(aid, name, format, used, kind, text, modified, (((object)fontChoice != null) ? (Tr.T("Cambiada por ") + fontChoice.Label + ". ") : "") + Tr.F("Celdas de {0}×{1} px en {2} hoja(s). Cada letra guarda su ancho: se puede ajustar el espaciado o dibujarla de nuevo con una fuente del ordenador.", f.CellW, f.CellH, f.Sheets) + (f.Editable ? "" : Tr.T(" Sus hojas están en ETC1 (con pérdida): al cambiarla se vuelven a comprimir y pierden un poco de calidad; para añadirle letras sueltas, mejor cambiarla entera.")), f.Editable && text.Any((char c) => FontEdit.CanDraw(c, f.Map.Keys)), CanSpace: true, CanReplace: true, f.CellW, f.CellH);
		}

		public (List<GlyphTile> Tiles, int Free) Tiles(Project p, string aid, byte[] data)
		{
			FontEdit f = new FontEdit(data);
			return (Tiles: (from m in f.Map
				orderby m.Value
				select new GlyphTile(m.Key, f.Glyph(m.Value), f.CellW, f.CellH, 1)).ToList(), Free: f.Sheets * f.PerSheet - f.Used);
		}

		public (byte[] Rgba, int W, int H)? Sample(Project p, string aid, byte[] data, string text, int maxW, Dictionary<char, GlyphArt>? preview, bool original, FontPlan? plan)
		{
			FontEdit f = new FontEdit(data);
			if (plan != null && f.Editable)
			{
				f.Add(plan.Add);
			}
			return FontPainter.Draw(text.Select((char c) =>
			{
				if (c != '\n')
				{
					Dictionary<char, GlyphArt>? dictionary = preview;
					if (dictionary == null || !dictionary.TryGetValue(c, out GlyphArt value))
					{
						if (!f.Map.TryGetValue(c, out var value2))
						{
							if (c != ' ')
							{
								return new FontPainter.Item(null, 0, 0, 0, 0);
							}
							return new FontPainter.Item(new byte[4], 1, 1, 0, Math.Max(2, f.CellW / 3));
						}
						return new FontPainter.Item(f.Glyph(value2), f.CellW, f.CellH, f.Width(value2).Left, f.Width(value2).Advance);
					}
					return new FontPainter.Item(value.Rgba, value.W, value.H, value.Left, value.Advance);
				}
				return FontPainter.Break;
			}), f.CellH + 2, maxW);
		}

		public (int CellW, int CellH, int Baseline, List<char> Chars) Cells(Project p, string aid, byte[] data)
		{
			FontEdit fontEdit = new FontEdit(data);
			return (CellW: fontEdit.CellW, CellH: fontEdit.CellH, Baseline: fontEdit.Baseline, Chars: fontEdit.Map.Keys.Where((char c) => c > ' ' && c < '\u2000').Union(Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿")).Distinct()
				.ToList());
		}

		public int AddLetters(Project p, string aid, FontPlan plan, Dictionary<char, GlyphArt>? drawn)
		{
			int num = 0;
			string text = new string(plan.Add.Where((char c) =>
			{
				Dictionary<char, GlyphArt>? dictionary = drawn;
				return dictionary == null || !dictionary.ContainsKey(c);
			}).ToArray());
			FontEdit fontEdit = new FontEdit(p.RawData(aid) ?? p.ReadAsset(aid));
			if (text.Length > 0 && fontEdit.Editable)
			{
				num += fontEdit.Add(text).Count;
			}
			if (drawn != null && drawn.Count > 0)
			{
				num += fontEdit.Redraw(drawn.Keys, (char c) => (!drawn.TryGetValue(c, out GlyphArt value)) ? (((byte[], sbyte, byte, byte)?)null) : new (byte[], sbyte, byte, byte)?((value.Rgba, (sbyte)Math.Clamp(value.Left, -128, 127), (byte)Math.Clamp(value.Glyph, 1, 255), (byte)Math.Clamp(value.Advance, 1, 255))));
			}
			if (num > 0)
			{
				p.SetRawNoTouch(aid, fontEdit.Build());
			}
			return num;
		}

		public int Redraw(Project p, string aid, Dictionary<char, GlyphArt> glyphs)
		{
			return p.ReplaceFontLetters(aid, glyphs.Keys, (char c) => (!glyphs.TryGetValue(c, out GlyphArt value)) ? (((byte[], sbyte, byte, byte)?)null) : new (byte[], sbyte, byte, byte)?((value.Rgba, (sbyte)Math.Clamp(value.Left, -128, 127), (byte)Math.Clamp(value.Glyph, 1, 255), (byte)Math.Clamp(value.Advance, 1, 255))));
		}
	}

	private sealed class GfdFormat : IFontFormat
	{
		public string Name => Tr.T("GFD (Capcom)");

		public bool OwnsTexts => false;

		public bool Is(byte[] data)
		{
			return Gfd.Is(data);
		}

		public GameFont Describe(Project p, string aid, string indexed, byte[] data, bool changed)
		{
			Gfd gfd = new Gfd(data);
			HashSet<char> have = gfd.Chars.ToHashSet();
			string kind = FontPainter.Kind(from x in gfd.Glyphs
				where Latin(x.Char)
				select x.W);
			string text = MissingOf(have);
			bool flag = Gfd.ForText(have);
			string name = p.FontName(aid);
			int count = gfd.Glyphs.Count;
			string missing = (flag ? text : "");
			bool modified = changed;
			FontChoice fontChoice = p.FontChoiceOf(aid);
			return new GameFont(aid, name, Tr.T("GFD (Capcom)"), count, kind, missing, modified, (((object)fontChoice != null) ? (Tr.T("Cambiada por ") + fontChoice.Label + ". ") : "") + (flag ? (Tr.F("Sus letras están en {0} textura(s) .tex aparte: cada una tiene su recuadro (del alto de la línea) y su avance. Al cambiarla, cada letra se dibuja en su recuadro, ", gfd.Textures) + Tr.T("o en un hueco libre de la textura si sale más ancha, y se apuntan su ancho y su avance.")) : Tr.T("Fuente de iconos o de otro idioma: no dibuja los textos traducidos, así que no se ofrece cambiarla.")), flag && text.Any((char c) => FontEdit.CanDraw(c, have)), CanSpace: false, flag, 0, (gfd.Glyphs.Count > 0) ? gfd.Glyphs.Max((Gfd.Glyph x) => x.H) : 0);
		}

		public (List<GlyphTile> Tiles, int Free) Tiles(Project p, string aid, byte[] data)
		{
			Gfd gfd = new Gfd(data);
			Tex[] item = p.GfdTextures(aid, gfd).Texs;
			Dictionary<int, byte[]> dictionary = new Dictionary<int, byte[]>();
			List<GlyphTile> list = new List<GlyphTile>();
			foreach (Gfd.Glyph glyph in gfd.Glyphs)
			{
				if (glyph.Texture < item.Length)
				{
					Tex tex = item[glyph.Texture];
					if (tex != null)
					{
						if (!dictionary.TryGetValue(glyph.Texture, out var value))
						{
							value = (dictionary[glyph.Texture] = tex.ToRgba());
						}
						byte[] array2 = new byte[glyph.W * glyph.H * 4];
						for (int i = 0; i < glyph.H && glyph.Y + i < tex.Height; i++)
						{
							Buffer.BlockCopy(value, ((glyph.Y + i) * tex.Width + glyph.X) * 4, array2, i * glyph.W * 4, Math.Min(glyph.W, tex.Width - glyph.X) * 4);
						}
						list.Add(new GlyphTile(glyph.Char, array2, glyph.W, glyph.H, 1));
						continue;
					}
				}
				list.Add(new GlyphTile(glyph.Char, null, 0, 0, 1));
			}
			return (Tiles: list, Free: -1);
		}

		public (byte[] Rgba, int W, int H)? Sample(Project p, string aid, byte[] data, string text, int maxW, Dictionary<char, GlyphArt>? preview, bool original, FontPlan? plan)
		{
			Gfd gfd = new Gfd(data);
			string[] source;
			Tex?[] texs;
			(source, texs) = p.GfdTextures(aid, gfd);
			if (original)
			{
				texs = source.Select((string i) => (i != null) ? new Tex(p.ReadAsset(i)) : null).ToArray();
			}
			if (plan != null)
			{
				Gfd.AddLetters(ref data, texs, plan.Add, out Dictionary<int, byte[]> changedTextures);
				gfd = new Gfd(data);
				foreach (var (num2, data2) in changedTextures)
				{
					texs[num2] = new Tex(data2);
				}
			}
			Dictionary<int, byte[]> images = new Dictionary<int, byte[]>();
			Dictionary<char, Gfd.Glyph> byChar = (from g in gfd.Glyphs
				group g by g.Char).ToDictionary((IGrouping<char, Gfd.Glyph> g) => g.Key, (IGrouping<char, Gfd.Glyph> g) => g.First());
			int lineH = ((gfd.Glyphs.Count > 0) ? (gfd.Glyphs.Max((Gfd.Glyph g) => g.H) + 2) : 16);
			return FontPainter.Draw(text.Select(Item).ToList(), lineH, maxW);
			FontPainter.Item Item(char c)
			{
				if (c == '\n')
				{
					return FontPainter.Break;
				}
				Dictionary<char, GlyphArt>? dictionary = preview;
				if (dictionary != null && dictionary.TryGetValue(c, out GlyphArt value))
				{
					return new FontPainter.Item(value.Rgba, value.W, value.H, 0, Math.Max(1, value.Advance - value.Left));
				}
				if (byChar.TryGetValue(c, out var value2) && value2.Texture < texs.Length)
				{
					Tex tex = texs[value2.Texture];
					if (tex != null)
					{
						if (!images.TryGetValue(value2.Texture, out byte[] value3))
						{
							value3 = (images[value2.Texture] = tex.ToRgba());
						}
						byte[] array3 = new byte[value2.W * value2.H * 4];
						for (int i = 0; i < value2.H && value2.Y + i < tex.Height; i++)
						{
							Buffer.BlockCopy(value3, ((value2.Y + i) * tex.Width + value2.X) * 4, array3, i * value2.W * 4, Math.Min(value2.W, tex.Width - value2.X) * 4);
						}
						int w = value2.W;
						int h = value2.H;
						int num3 = (int)(value2.Raw3 & 0xFFF);
						return new FontPainter.Item(array3, w, h, 0, (num3 > 0) ? num3 : value2.W);
					}
				}
				if (c != ' ')
				{
					return new FontPainter.Item(null, 0, 0, 0, 0);
				}
				return new FontPainter.Item(new byte[4], 1, 1, 0, lineH / 3);
			}
		}

		public (int CellW, int CellH, int Baseline, List<char> Chars) Cells(Project p, string aid, byte[] data)
		{
			Gfd gfd = new Gfd(data);
			Tex[] textures = p.GfdTextures(aid, gfd).Ids.Select((string i) => (i != null) ? new Tex(p.ReadAsset(i)) : null).ToArray();
			int num = gfd.Glyphs.Max((Gfd.Glyph x) => x.H);
			return (CellW: num * 2, CellH: num, Baseline: gfd.Baseline(textures), Chars: gfd.Chars.Where((char c) => c >= ' ' && c < '\u2000').Union(Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿")).Distinct()
				.ToList());
		}

		public int AddLetters(Project p, string aid, FontPlan plan, Dictionary<char, GlyphArt>? drawn)
		{
			int num = 0;
			string text = new string(plan.Add.Where((char c) =>
			{
				Dictionary<char, GlyphArt>? dictionary = drawn;
				return dictionary == null || !dictionary.ContainsKey(c);
			}).ToArray());
			if (text.Length > 0)
			{
				num += p.AddGfdLetters(aid, text).Count;
			}
			if (drawn != null && drawn.Count > 0)
			{
				byte[] gfd = p.RawData(aid) ?? p.ReadAsset(aid);
				(string?[] Ids, Tex?[] Texs) tuple = p.GfdTextures(aid, new Gfd(gfd));
				string[] item = tuple.Ids;
				Tex[] item2 = tuple.Texs;
				num += Gfd.Redraw(ref gfd, item2, drawn, out Dictionary<int, byte[]> changedTextures);
				p.SetRawNoTouch(aid, gfd);
				foreach (var (num3, data) in changedTextures)
				{
					p.SetRawNoTouch(item[num3], data);
				}
			}
			return num;
		}

		public int Redraw(Project p, string aid, Dictionary<char, GlyphArt> glyphs)
		{
			byte[] gfd = p.ReadAsset(aid);
			(string?[] Ids, Tex?[] Texs) tuple = p.GfdTextures(aid, new Gfd(gfd));
			string[] item = tuple.Ids;
			Tex[] item2 = tuple.Texs;
			int num = Gfd.Redraw(ref gfd, item2, glyphs, out Dictionary<int, byte[]> changedTextures);
			if (num > 0)
			{
				p.SetRawNoTouch(aid, gfd);
				foreach (var (num3, data) in changedTextures)
				{
					p.SetRawNoTouch(item[num3], data);
				}
				p.Touch();
			}
			return num;
		}

		public void Revert(Project p, string aid)
		{
			try
			{
				string[] item = p.GfdTextures(aid, new Gfd(p.ReadAsset(aid))).Ids;
				foreach (string text in item)
				{
					if (text != null && p.RawModified(text))
					{
						p.RevertRaw(text);
					}
				}
			}
			catch (InvalidDataException)
			{
			}
		}
	}

	private sealed class DmrFormat : IFontFormat
	{
		public string Name => Tr.T("DMR (tri-Ace)");

		public bool OwnsTexts => true;

		public bool Is(byte[] data)
		{
			return TriAceDmr.Is(data);
		}

		public GameFont Describe(Project p, string aid, string indexed, byte[] data, bool changed)
		{
			TriAceDmr triAceDmr = new TriAceDmr(data);
			List<int> adv = triAceDmr.LatinAdvances().ToList();
			int item = triAceDmr.Metrics().Cell;
			string name = p.FontName(aid);
			int glyphCount = triAceDmr.GlyphCount;
			string kind = ((adv.Distinct().Count() > 1 && adv.Max() >= item) ? Tr.F("mixta: letras de {0} px y letras latinas estrechas ({1}–{2} px)", adv.Max(), adv.Where((int a) => a < adv.Max()).DefaultIfEmpty(0).Min(), adv.Where((int a) => a < adv.Max()).DefaultIfEmpty(0).Max()) : FontPainter.Kind(adv));
			string missing = MissingOf(triAceDmr.Chars.ToHashSet());
			bool modified = changed || p.FontChoiceOf(aid) != null;
			FontChoice fontChoice = p.FontChoiceOf(aid);
			return new GameFont(aid, name, Tr.T("DMR (tri-Ace, dentro de los mensajes)"), glyphCount, kind, missing, modified, (((object)fontChoice != null) ? (Tr.T("Cambiada por ") + fontChoice.Label + Tr.T(": al exportar, los textos traducidos se escriben con esas letras (los que no se traducen siguen con las del juego). ")) : Tr.T("Al exportar, la traducción usa las letras latinas estrechas del propio juego y un espacio de verdad; las letras que no tiene (ñ, tildes, ¿, ¡, F, Q, z…) se dibujan estrechas a partir de las suyas. ")) + Tr.F("La fuente va dentro del archivo de mensajes, en celdas de {0}×{1} px, y tiene {2} huecos libres para letras nuevas", item, item, triAceDmr.Room) + ((triAceDmr.GlyphCount < 300) ? Tr.T(": es la de los créditos, solo con las letras que usan; para escribir otras, cámbiala por una fuente del ordenador. ") : Tr.T("; las letras japonesas se quedan como están. ")) + Tr.T("La muestra de abajo es como saldrá."), CanAddLetters: false, CanSpace: false, CanReplace: true, item, item);
		}

		public (List<GlyphTile> Tiles, int Free) Tiles(Project p, string aid, byte[] data)
		{
			TriAceDmr triAceDmr = (TriAceDmr)p.TranslatedMessages(aid);
			return (Tiles: triAceDmr.Tiles(), Free: triAceDmr.Room);
		}

		public (byte[] Rgba, int W, int H)? Sample(Project p, string aid, byte[] data, string text, int maxW, Dictionary<char, GlyphArt>? preview, bool original, FontPlan? plan)
		{
			return new TriAceDmr(data)
			{
				Override = (original ? null : (preview ?? p.FontOverride(aid))),
				Remove = (original ? "" : ((plan ?? p.FontPlanOf(aid))?.Remove ?? ""))
			}.DrawSample(text, maxW);
		}

		public (int CellW, int CellH, int Baseline, List<char> Chars) Cells(Project p, string aid, byte[] data)
		{
			var (num, item) = new TriAceDmr(data).Metrics();
			return (CellW: num, CellH: num, Baseline: item, Chars: TriAceDmr.ReplacedChars.ToList());
		}

		public int AddLetters(Project p, string aid, FontPlan plan, Dictionary<char, GlyphArt>? drawn)
		{
			if (drawn != null && drawn.Count > 0)
			{
				Dictionary<char, GlyphArt> dictionary = new Dictionary<char, GlyphArt>(p.FontOverride(aid) ?? new Dictionary<char, GlyphArt>());
				foreach (var (key, value) in drawn)
				{
					dictionary[key] = value;
				}
				p.SetFontOverride(aid, null, dictionary);
			}
			return plan.Add.Length;
		}

		public int Redraw(Project p, string aid, Dictionary<char, GlyphArt> glyphs)
		{
			return glyphs.Count;
		}

		public string Overflow(Project p, string aid)
		{
			return Limits(p, aid).Overflow;
		}

		public (string Overflow, int SizeOver, bool Compacted) Limits(Project p, string aid)
		{
			TriAceDmr triAceDmr = (TriAceDmr)p.TranslatedMessages(aid);
			triAceDmr.Build();
			return (Overflow: triAceDmr.Overflow, SizeOver: triAceDmr.SizeOver, Compacted: triAceDmr.Compacted);
		}
	}

	private sealed class XfFormat : IFontFormat
	{
		public string Name => Tr.T("XF (Level-5)");

		public bool OwnsTexts => false;

		public bool Is(byte[] data)
		{
			return Xf.Is(data);
		}

		public GameFont Describe(Project p, string aid, string indexed, byte[] data, bool changed)
		{
			return new GameFont(aid, p.FontName(aid), Tr.T("XF (Level-5)"), indexed.Length, "?", MissingOf(indexed.ToHashSet()), changed, Tr.T("La app lee qué letras tiene, pero aún no puede dibujarla ni cambiarla: la tabla que dice dónde está cada letra en su imagen va comprimida y su formato aún no se conoce entero, así que reescribirla podría romper el texto del juego."), CanAddLetters: false, CanSpace: false, CanReplace: false, 0, 0);
		}

		public (List<GlyphTile> Tiles, int Free) Tiles(Project p, string aid, byte[] data)
		{
			return (Tiles: new List<GlyphTile>(), Free: 0);
		}

		public (byte[] Rgba, int W, int H)? Sample(Project p, string aid, byte[] data, string text, int maxW, Dictionary<char, GlyphArt>? preview, bool original, FontPlan? plan)
		{
			return null;
		}

		public (int CellW, int CellH, int Baseline, List<char> Chars) Cells(Project p, string aid, byte[] data)
		{
			throw new InvalidDataException(Tr.T("La app no sabe cambiar esta fuente: ") + Name);
		}

		public int AddLetters(Project p, string aid, FontPlan plan, Dictionary<char, GlyphArt>? drawn)
		{
			throw new InvalidDataException(Tr.T("La app no sabe cambiar esta fuente: ") + Name);
		}

		public int Redraw(Project p, string aid, Dictionary<char, GlyphArt> glyphs)
		{
			throw new InvalidDataException(Tr.T("La app no sabe cambiar esta fuente: ") + Name);
		}
	}

	private sealed class Fn7cFormat : IFontFormat
	{
		public string Name => Tr.T("FN7C (Bandai Namco)");

		public bool OwnsTexts => false;

		public bool Is(byte[] data)
		{
			return Fn7c.Is(data);
		}

		public GameFont Describe(Project p, string aid, string indexed, byte[] data, bool changed)
		{
			Fn7c f = new Fn7c(data);
			string missing = MissingOf(f.Chars);
			string kind = FontPainter.Kind(f.Chars.Where((char c) => Latin(c)).Select((char c) => f.Get(c)?.Advance ?? 0).Where((int a) => a > 0));
			bool can = f.Editable && missing.Any((char c) => FontEdit.CanDraw(c, f.Chars));
			string note = Tr.F("Letras en filas de un atlas de {0} px de alto de línea. Las letras que faltan se dibujan a partir de su letra base (con el estilo de la fuente) y se pegan en el espacio libre del atlas.", f.LineHeight);
			return new GameFont(aid, p.FontName(aid), "FN7C", f.Chars.Count, kind, missing, changed, note + (f.Editable ? "" : Tr.T(" Esta fuente tiene un atlas que la app no sabe editar.")), can, CanSpace: false, CanReplace: false, 0, f.LineHeight);
		}

		public (List<GlyphTile> Tiles, int Free) Tiles(Project p, string aid, byte[] data)
		{
			Fn7c f = new Fn7c(data);
			List<GlyphTile> list = new List<GlyphTile>();
			foreach (char c in f.Chars.OrderBy((char x) => x))
			{
				byte[]? rgba = f.Rgba(c, out Fn7c.Entry? e);
				list.Add(new GlyphTile(c, rgba, e?.W ?? 0, e?.H ?? 0, 1));
			}
			return (Tiles: list, Free: -1);
		}

		public (byte[] Rgba, int W, int H)? Sample(Project p, string aid, byte[] data, string text, int maxW, Dictionary<char, GlyphArt>? preview, bool original, FontPlan? plan)
		{
			Fn7c f = new Fn7c(data);
			if (plan != null && f.Editable)
			{
				f.Add(plan.Add);
			}
			return FontPainter.Draw(text.Select((char c) =>
			{
				if (c == '\n')
				{
					return FontPainter.Break;
				}
				byte[]? rgba = f.Rgba(c, out Fn7c.Entry? e);
				if (rgba != null && e != null)
				{
					return new FontPainter.Item(rgba, e.W, e.H, e.Left, Math.Max(1, e.Advance));
				}
				return (c == ' ') ? new FontPainter.Item(new byte[4], 1, 1, 0, Math.Max(2, f.LineHeight / 3)) : new FontPainter.Item(null, 0, 0, 0, 0);
			}), f.LineHeight + 2, maxW);
		}

		public (int CellW, int CellH, int Baseline, List<char> Chars) Cells(Project p, string aid, byte[] data)
		{
			Fn7c f = new Fn7c(data);
			return (CellW: f.LineHeight * 2, CellH: f.LineHeight, Baseline: f.LineHeight - 1, Chars: f.Chars.Where((char c) => c >= ' ' && c < ' ').Union(Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿")).Distinct().ToList());
		}

		public int AddLetters(Project p, string aid, FontPlan plan, Dictionary<char, GlyphArt>? drawn)
		{
			Fn7c f = new Fn7c(p.RawData(aid) ?? p.ReadAsset(aid));
			if (!f.Editable)
			{
				throw new InvalidDataException(Tr.T("La app no sabe cambiar esta fuente: ") + Name);
			}
			int n = f.Add(plan.Add).Count;
			if (n > 0)
			{
				p.SetRawNoTouch(aid, f.Build());
			}
			return n;
		}

		public int Redraw(Project p, string aid, Dictionary<char, GlyphArt> glyphs)
		{
			throw new InvalidDataException(Tr.T("La app no sabe cambiar esta fuente: ") + Name);
		}
	}

	private sealed class FeBfntFormat : IFontFormat
	{
		public string Name => Tr.T("BFNT (Fire Emblem)");

		public bool OwnsTexts => false;

		public bool Is(byte[] data)
		{
			return FeBfnt.Is(data);
		}

		public GameFont Describe(Project p, string aid, string indexed, byte[] data, bool changed)
		{
			FeBfnt feBfnt = new FeBfnt(data);
			string kind = FontPainter.Kind(from g in feBfnt.Glyphs
				where Latin(g.C)
				select g.Advance);
			int num = ((feBfnt.Glyphs.Count != 0) ? ((int)feBfnt.Glyphs.Average((FeBfnt.Glyph g) => g.Top + g.H)) : 0);
			return new GameFont(aid, p.FontName(aid), Name, feBfnt.Chars.Count(), kind, MissingOf(feBfnt.Chars.ToHashSet()), changed, Tr.F("Letras de hasta {0} px en {1} página(s) de {2}×{3}. La app lee y dibuja sus letras, pero aún no puede añadirle las que faltan: su formato es propio de este juego y hay que escribirlo con cuidado.", feBfnt.Glyphs.Max((FeBfnt.Glyph g) => g.H), feBfnt.Pages, feBfnt.PageW, feBfnt.PageH), CanAddLetters: false, CanSpace: false, CanReplace: false, num, num);
		}

		public (List<GlyphTile> Tiles, int Free) Tiles(Project p, string aid, byte[] data)
		{
			FeBfnt f = new FeBfnt(data);
			Math.Max(8, f.Glyphs.Max((FeBfnt.Glyph g) => Math.Max(g.W, g.H)));
			return (Tiles: (from g in f.Glyphs
				group g by g.C into g
				select g.First() into g
				orderby g.C
				select new GlyphTile(g.C, f.Picture(g), Math.Max(1, g.W), Math.Max(1, g.H), 1)).ToList(), Free: 0);
		}

		public (byte[] Rgba, int W, int H)? Sample(Project p, string aid, byte[] data, string text, int maxW, Dictionary<char, GlyphArt>? preview, bool original, FontPlan? plan)
		{
			FeBfnt feBfnt = new FeBfnt(data);
			Dictionary<char, FeBfnt.Glyph> dictionary = (from g in feBfnt.Glyphs
				group g by g.C).ToDictionary((IGrouping<char, FeBfnt.Glyph> g) => g.Key, (IGrouping<char, FeBfnt.Glyph> g) => g.First());
			List<FeBfnt.Glyph> source = feBfnt.Glyphs.Where((FeBfnt.Glyph g) => Latin(g.C)).DefaultIfEmpty(feBfnt.Glyphs[0]).ToList();
			int num = source.Max((FeBfnt.Glyph g) => g.Top);
			int num2 = Math.Max(0, source.Max((FeBfnt.Glyph g) => g.H - g.Top));
			int num3 = Math.Max(8, num + num2 + 2);
			List<FontPainter.Item> list = new List<FontPainter.Item>();
			string text2 = text.Replace("\r\n", "\n");
			foreach (char c in text2)
			{
				if (c == '\n')
				{
					list.Add(FontPainter.Break);
					continue;
				}
				if (!dictionary.TryGetValue(c, out var value))
				{
					list.Add(new FontPainter.Item(null, 0, 0, 0, Math.Max(4, num3 / 2)));
					continue;
				}
				byte[] src = feBfnt.Picture(value);
				int num5 = Math.Max(1, value.W);
				byte[] array = new byte[num5 * num3 * 4];
				for (int num6 = 0; num6 < value.H; num6++)
				{
					int num7 = num - value.Top + num6;
					if (num7 >= 0 && num7 < num3)
					{
						Buffer.BlockCopy(src, num6 * num5 * 4, array, num7 * num5 * 4, num5 * 4);
					}
				}
				list.Add(new FontPainter.Item(array, num5, num3, value.Left, value.Advance));
			}
			return FontPainter.Draw(list, num3 + 2, maxW);
		}

		public (int CellW, int CellH, int Baseline, List<char> Chars) Cells(Project p, string aid, byte[] data)
		{
			throw new InvalidDataException(Tr.T("La app aún no sabe cambiar esta fuente: ") + Name);
		}

		public int AddLetters(Project p, string aid, FontPlan plan, Dictionary<char, GlyphArt>? drawn)
		{
			throw new InvalidDataException(Tr.T("La app aún no sabe cambiar esta fuente: ") + Name);
		}

		public int Redraw(Project p, string aid, Dictionary<char, GlyphArt> glyphs)
		{
			throw new InvalidDataException(Tr.T("La app aún no sabe cambiar esta fuente: ") + Name);
		}
	}

	public sealed record RefitChange(string File, string Key, string Old, string New);

	public const int IndexVersion = 20;

	public const string DetectedGroup = "Detectado automáticamente (experimental)";

	public static bool IsDetectedGroup(string? group) => group == DetectedGroup || group == "Detected automatically (experimental)";

	public const char Sep = '|';

	public static readonly Dictionary<string, string> Games = new Dictionary<string, string>
	{
		["00040000000F1E00"] = Tr.T("Dual Destinies (EUR)"),
		["00040000000F1400"] = Tr.T("Dual Destinies (USA)"),
		["000400000018FA00"] = Tr.T("Spirit of Justice (EUR)")
	};

	public static readonly Dictionary<string, string> OtherGames = new Dictionary<string, string>
	{
		["0004000000053F00"] = Tr.T("Super Mario 3D Land (EUR)"),
		["0004000000054000"] = Tr.T("Super Mario 3D Land (USA)"),
		["00040000001D1500"] = Tr.T("Mario & Luigi: Bowser's Inside Story (EUR)"),
		["00040000000A8900"] = Tr.T("El profesor Layton y la máscara de los prodigios (EUR)"),
		["0004000000133300"] = Tr.T("Phoenix Wright: Ace Attorney Trilogy (EUR)"),
		["0004000000065C00"] = Tr.T("Labyrinth no Kanata (Beyond the Labyrinth, JPN)")
	};

	public static readonly Dictionary<string, string> GameNotes = new Dictionary<string, string>
	{
		["00040000000A8900"] = Tr.T("Motor de Level-5 (archivos .fa): diálogos, puzles, menús, imágenes, audio y vídeos editables."),
		["0004000000065C00"] = Tr.T("Motor de tri-Ace: los mensajes (archivos DMR, en japonés con su propia fuente) se editan en Textos y al exportar se dibujan en la fuente las letras españolas que falten; los sonidos de los paquetes mpak, en Audio. Los créditos aún no se editan."),
		["0004000000133300"] = Tr.T("Usa un formato propio de Capcom (pack.dat): la app lo abre y analiza, pero los guiones usan una codificación propia que aún no se lee. Por ahora: audio y exportar.")
	};

	private static readonly string[] GroupOrder = new string[28]
	{
		Tr.T("Episodio 1"), Tr.T("Episodio 2"), Tr.T("Episodio 3"), Tr.T("Episodio 4"), Tr.T("Episodio 5"), Tr.T("Episodio especial"), "Psicoscopio", "Inicio", Tr.T("Capítulo 1"), Tr.T("Capítulo 2"),
		Tr.T("Capítulo 3"), Tr.T("Capítulo 4"), Tr.T("Capítulo 5"), Tr.T("Capítulo 6"), Tr.T("Capítulo 7"), Tr.T("Capítulo 8"), Tr.T("Capítulo 9"), "Puzles", Tr.T("Puzles · instrucciones"), Tr.T("Resúmenes de la historia"),
		"Diario", Tr.T("Objetos encontrados"), Tr.T("Minijuego del robot"), Tr.T("Minijuego de la tienda"), Tr.T("Minijuego del conejo"), "Minijuegos", Tr.T("Menús y sistema"), Tr.T("Depuración")
	};

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	public readonly string Id;

	public readonly string Dir;

	public JsonObject Meta;

	public Dictionary<string, Dictionary<string, string>> Texts;

	public ProjectIndex? Index;

	private readonly object gate = new object();

	private readonly Dictionary<string, Container> arcCache = new Dictionary<string, Container>();

	private readonly Dictionary<string, IMessages> gmdCache = new Dictionary<string, IMessages>();

	private static readonly ConcurrentDictionary<string, object> opening = new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);

	private static readonly (string Pattern, string Name)[] Languages = new (string, string)[11]
	{
		("english|_en$|^en$|usen|euen", Tr.T("Inglés")),
		("spanish|_sp$|_es$|^es$|^sp$", Tr.T("Español")),
		("french|_fr$|^fr$", Tr.T("Francés")),
		("german|_ge$|_de$|^de$|^ge$", Tr.T("Alemán")),
		("italian|_it$|^it$", "Italiano"),
		("dutch|_nl$|^nl$|_du$", Tr.T("Neerlandés")),
		("portug|_pt$|^pt$", Tr.T("Portugués")),
		("russian|_ru$|^ru$", "Ruso"),
		("japan|_ja$|_jp$|^ja$|^jp$", Tr.T("Japonés")),
		("korean|_ko$|_kr$|^ko$", "Coreano"),
		("chinese|_zh$|_cn$|_tw$|^zh$", "Chino")
	};

	private static readonly Dictionary<string, string> Folders3ds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["LayoutData"] = "Interfaz",
		["Lyt"] = "Interfaz",
		["Layout"] = "Interfaz",
		["ObjectData"] = "Objetos",
		["Obj"] = "Objetos",
		["StageData"] = "Niveles",
		["EffectData"] = "Efectos",
		["SystemData"] = "Sistema",
		["Sys"] = "Sistema",
		["MessageData"] = "Mensajes",
		["Msg"] = "Mensajes",
		["SoundData"] = "Sonido",
		["Snd"] = "Sonido",
		["Font"] = "Fuentes"
	};

	private static readonly Dictionary<string, string> L5TextFolders = new Dictionary<string, string>
	{
		["19"] = Tr.T("Resúmenes de la historia"),
		["30"] = Tr.T("Objetos encontrados"),
		["40"] = "Diario",
		["50"] = "Puzles",
		["52"] = Tr.T("Puzles · instrucciones"),
		["80"] = Tr.T("Minijuego del robot"),
		["81"] = Tr.T("Minijuego de la tienda"),
		["82"] = Tr.T("Minijuego del conejo")
	};

	private static readonly Dictionary<string, string> L5ImageFolders = new Dictionary<string, string>
	{
		["menu"] = Tr.T("Menús"),
		["img"] = "Ilustraciones",
		["chr"] = "Personajes",
		["npc"] = Tr.T("Personajes secundarios"),
		["nazo"] = "Puzles",
		["nkl"] = Tr.T("Escenarios de puzle"),
		["map"] = "Mapas",
		["mini"] = "Minijuegos",
		["gmp"] = "Minijuegos",
		["evt"] = "Escenas",
		["spr"] = "Sprites",
		["ar"] = "Logotipos",
		["fnt"] = "Fuentes",
		["efp"] = "Efectos",
		["sky"] = "Cielos",
		["fix.xr"] = "Sistema"
	};

	private static readonly string[] L5ImageOrder = new string[17]
	{
		Tr.T("Menús"), "Ilustraciones", "Logotipos", "Fuentes", "Puzles", Tr.T("Escenarios de puzle"), "Minijuegos", "Sprites", "Personajes", Tr.T("Personajes secundarios"),
		"Escenas", "Mapas", "Cielos", "Efectos", "Sistema", Tr.T("Icono y banner"), Tr.T("Otras imágenes")
	};

	public static readonly string[] AudioGroups = new string[5] { "Voces", Tr.T("Música"), Tr.T("Audio de escenas"), "Efectos", "Otros" };

	private static readonly Dictionary<string, string> Characters = new Dictionary<string, string>
	{
		["naruhodo"] = "Phoenix",
		["odoroki"] = "Apollo",
		["kokone"] = "Athena",
		["mitsurugi"] = "Edgeworth",
		["yugami"] = "Blackquill",
		["garyu"] = "Klavier",
		["auchi"] = "Payne",
		["mayoi"] = "Maya",
		["saibancho"] = "Juez",
		["druk"] = "Dhurke",
		["garan"] = "Ga'ran",
		["nayuta"] = "Nahyuta",
		["reifa"] = "Rayfa",
		["gaya"] = "Gaya",
		["saishi"] = "Sacerdote",
		["souheis"] = "Monjes"
	};

	private static readonly Dictionary<string, string> Shouts = new Dictionary<string, string>
	{
		["igiari"] = Tr.T("¡Protesto!"),
		["matta"] = Tr.T("¡Un momento!"),
		["kurae"] = Tr.T("¡Toma ya!"),
		["kokoda"] = Tr.T("¡Aquí está!"),
		["sokoda"] = Tr.T("¡Ahí está!"),
		["damarina"] = Tr.T("¡Silencio!")
	};

	private static readonly Regex VoiceLayer = new Regex("_(voice|vo)$", RegexOptions.IgnoreCase);

	private static readonly Regex SceneWord = new Regex("(?<![a-z])(mov|movie|mv|demo|anm|scene|cut|cutscene|event|evm|fmv|cinema|op|ed)(?![a-z])", RegexOptions.IgnoreCase);

	public const string ExeCode = "@exefs/code";

	private readonly Dictionary<string, HashSet<char>?> fontCache = new Dictionary<string, HashSet<char>>();

	private const string SpanishLetters = "ñÑáéíóúÁÉÍÓÚüÜ¡¿";

	private string? primaryFont;

	private bool primaryKnown;

	private readonly Dictionary<string, TriAceDmr> boxFiles = new Dictionary<string, TriAceDmr>();

	private IReadOnlyList<ViewStyle>? views;

	public const string CreditsFile = "creditos_traduccion.txt";

	private const long BigArchive = 33554432L;

	private const int LogExamples = 8;

	private const int LogDumps = 3;

	private const int LogDumpFormats = 12;

	private const int LogMaxChars = 1900000;

	private const int LogSampleMax = 16777216;

	private static readonly IFontFormat[] FontFormats = new IFontFormat[6]
	{
		new BcfntFormat(),
		new GfdFormat(),
		new DmrFormat(),
		new XfFormat(),
		new FeBfntFormat(),
		new Fn7cFormat()
	};

	private readonly Dictionary<string, Dictionary<char, GlyphArt>?> overrideCache = new Dictionary<string, Dictionary<char, GlyphArt>>();

	private static readonly (string Word, string Name)[] LangWords = new (string, string)[18]
	{
		("english", Tr.T("Inglés")),
		("spanish", Tr.T("Español")),
		("espanol", Tr.T("Español")),
		(Tr.T("español"), Tr.T("Español")),
		("castellano", Tr.T("Español")),
		("french", Tr.T("Francés")),
		("francais", Tr.T("Francés")),
		("français", Tr.T("Francés")),
		("german", Tr.T("Alemán")),
		("deutsch", Tr.T("Alemán")),
		("italian", "Italiano"),
		("dutch", Tr.T("Neerlandés")),
		("nederlands", Tr.T("Neerlandés")),
		("portug", Tr.T("Portugués")),
		("russian", "Ruso"),
		("japan", Tr.T("Japonés")),
		("korean", "Coreano"),
		("chinese", "Chino")
	};

	private static readonly Dictionary<string, string> LangCodes = new Dictionary<string, string>
	{
		["en"] = Tr.T("Inglés"),
		["eng"] = Tr.T("Inglés"),
		["es"] = Tr.T("Español"),
		["sp"] = Tr.T("Español"),
		["spa"] = Tr.T("Español"),
		["esp"] = Tr.T("Español"),
		["spn"] = Tr.T("Español"),
		["fr"] = Tr.T("Francés"),
		["fra"] = Tr.T("Francés"),
		["fre"] = Tr.T("Francés"),
		["de"] = Tr.T("Alemán"),
		["ge"] = Tr.T("Alemán"),
		["ger"] = Tr.T("Alemán"),
		["deu"] = Tr.T("Alemán"),
		["it"] = "Italiano",
		["ita"] = "Italiano",
		["nl"] = Tr.T("Neerlandés"),
		["du"] = Tr.T("Neerlandés"),
		["dut"] = Tr.T("Neerlandés"),
		["nld"] = Tr.T("Neerlandés"),
		["pt"] = Tr.T("Portugués"),
		["por"] = Tr.T("Portugués"),
		["ru"] = "Ruso",
		["rus"] = "Ruso",
		["ja"] = Tr.T("Japonés"),
		["jp"] = Tr.T("Japonés"),
		["jpn"] = Tr.T("Japonés"),
		["ko"] = "Coreano",
		["kr"] = "Coreano",
		["kor"] = "Coreano",
		["zh"] = "Chino",
		["cn"] = "Chino",
		["tw"] = "Chino",
		["chn"] = "Chino",
		["twn"] = "Chino",
		["chs"] = "Chino",
		["cht"] = "Chino"
	};

	private static readonly HashSet<string> EnglishRegions = new HashSet<string> { "us", "usa", "uk", "gb" };

	private static readonly Dictionary<string, string> MoreCodes = new Dictionary<string, string>
	{
		["pl"] = "Polaco",
		["sv"] = "Sueco",
		["da"] = Tr.T("Danés"),
		["no"] = "Noruego",
		["fi"] = Tr.T("Finés"),
		["el"] = "Griego",
		["gr"] = "Griego",
		["tr"] = "Turco",
		["cs"] = "Checo",
		["cz"] = "Checo",
		["hu"] = Tr.T("Húngaro"),
		["ca"] = Tr.T("Catalán"),
		["br"] = Tr.T("Portugués")
	};

	private static readonly Regex RegionLang = new Regex("^(us|eu|uk|gb|jp|kr|cn|tw|na)(en|es|sp|fr|de|ge|it|nl|pt|ru|ja|ko|zh)$", RegexOptions.Compiled);

	private static readonly Regex Word = new Regex("[\\p{L}\\p{N}]+", RegexOptions.Compiled);

	private ProjectIndex? twinsFor;

	private Dictionary<string, (string Name, int At, int Len)>? twins;

	private static readonly Dictionary<char, string> LetterCodes = new Dictionary<char, string>
	{
		['E'] = Tr.T("Inglés"),
		['U'] = Tr.T("Inglés"),
		['F'] = Tr.T("Francés"),
		['G'] = Tr.T("Alemán"),
		['D'] = Tr.T("Alemán"),
		['I'] = "Italiano",
		['S'] = Tr.T("Español"),
		['J'] = Tr.T("Japonés"),
		['K'] = "Coreano",
		['C'] = "Chino",
		['N'] = Tr.T("Neerlandés"),
		['H'] = Tr.T("Neerlandés"),
		['P'] = Tr.T("Portugués"),
		['R'] = "Ruso"
	};

	private static readonly (string Name, string[] Words)[] StopWords = new (string, string[])[7]
	{
		(Tr.T("Inglés"), new string[14]
		{
			"the", "you", "and", "is", "to", "of", "it", "that", "your", "what",
			"will", "do", "this", "be"
		}),
		(Tr.T("Francés"), new string[13]
		{
			"le", "les", "vous", "et", "est", "pas", "une", "des", "je", "tu",
			"au", "du", "ce"
		}),
		(Tr.T("Alemán"), new string[17]
		{
			"der", "die", "und", "ist", "nicht", "sie", "ich", "das", "du", "ein",
			"dich", "den", "wir", "mit", "zu", "willst", "auf"
		}),
		("Italiano", new string[14]
		{
			"il", "che", "di", "non", "per", "sono", "gli", "è", "della", "vuoi",
			"questo", "mi", "ti", "ho"
		}),
		(Tr.T("Español"), new string[12]
		{
			"el", "los", "es", "una", "por", "las", Tr.T("qué"), "con", "del", "se",
			"lo", "quieres"
		}),
		(Tr.T("Neerlandés"), new string[10] { "het", "een", "niet", "van", "ik", "je", "dat", "zijn", "wat", "de" }),
		(Tr.T("Portugués"), new string[10] { "não", "você", "os", "uma", "é", "do", "da", "que", "em", "para" })
	};

	private Dictionary<string, string>? textKeys;

	private const string LearnedFile = "aprendido.json";

	private Dictionary<string, HashSet<string>>? drafts;

	private List<GlossaryEntry>? glossary;

	public const uint RegionFreeMask = 2147483647u;

	public static readonly (string Code, string Name, uint Mask)[] Regions = new (string, string, uint)[7]
	{
		("JPN", Tr.T("Japón"), 1u),
		("USA", Tr.T("América"), 2u),
		("EUR", "Europa", 4u),
		("AUS", "Australia", 8u),
		("CHN", "China", 16u),
		("KOR", "Corea", 32u),
		("TWN", Tr.T("Taiwán"), 64u)
	};

	public static readonly (string Code, string Name)[] LocaleLanguages = new (string, string)[12]
	{
		("ES", Tr.T("Español")),
		("EN", Tr.T("Inglés")),
		("JP", Tr.T("Japonés")),
		("FR", Tr.T("Francés")),
		("DE", Tr.T("Alemán")),
		("IT", "Italiano"),
		("NL", Tr.T("Neerlandés")),
		("PT", Tr.T("Portugués")),
		("RU", "Ruso"),
		("KO", "Coreano"),
		("ZH", "Chino"),
		("TW", Tr.T("Chino tradicional"))
	};

	private readonly Dictionary<string, Timer> burnTimers = new Dictionary<string, Timer>();

	private readonly Dictionary<string, SemaphoreSlim> sceneLocks = new Dictionary<string, SemaphoreSlim>();

	private readonly Dictionary<string, double> burning = new Dictionary<string, double>();

	private readonly Dictionary<string, string> burnProblems = new Dictionary<string, string>();

	public static string AppDir
	{
		get
		{
			string? home = Environment.GetEnvironmentVariable("KIRI_HOME");
			if (!string.IsNullOrWhiteSpace(home) && Directory.Exists(home))
			{
				return home.TrimEnd('\\', '/');
			}
			return Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
		}
	}

	public static string ProjectsDir { get; set; } = Path.Combine(AppDir, "output", "Projects");

	public string Name => ((string?)Meta["name"]) ?? "Proyecto";

	public string RomFs => (string?)Meta["romfs"];

	public string TitleId => ((string?)Meta["title_id"]) ?? "00040000000F1E00";

	public string Game
	{
		get
		{
			if ((bool?)Meta["title_id_guess"] != true || !(Engine != "mt"))
			{
				return GameName(TitleId, (string?)Meta["game"]);
			}
			return ((string?)Meta["game"]) ?? Tr.T("Juego de 3DS");
		}
	}

	public string Engine => Index?.Engine ?? "mt";

	public bool IsAceAttorney => Engine == "mt";

	public bool Dirty => (bool?)Meta["dirty"] == true;

	public string? SavePath => (string?)Meta["save_path"];

	public string Uid => ((string?)Meta["uid"]) ?? Id;

	public string TranslatedBy
	{
		get
		{
			return ((string?)Meta["translated_by"]) ?? "";
		}
		set
		{
			value = (value ?? "").Trim();
			if (!(value == TranslatedBy))
			{
				Meta["translated_by"] = value;
				SaveMeta();
				Touch();
			}
		}
	}

	public string CreditLine => Brand.Credit(TranslatedBy);

	public string HomeShort
	{
		get
		{
			return ((string?)Meta["home_short"]) ?? "";
		}
		set
		{
			value = Clip(value, 63);
			if (!(value == HomeShort))
			{
				Meta["home_short"] = value;
				SaveMeta();
				Touch();
			}
		}
	}

	public string HomeLong
	{
		get
		{
			return ((string?)Meta["home_long"]) ?? "";
		}
		set
		{
			value = Clip(value, 127);
			if (!(value == HomeLong))
			{
				Meta["home_long"] = value;
				SaveMeta();
				Touch();
			}
		}
	}

	private string IconFile => Path.Combine(Dir, "icon.smdh");

	private string CodePath => Path.Combine(Dir, "code.bin");

	public IReadOnlyList<ViewStyle> Views => views ?? (views = BuildViewList());

	public bool AutoWraps
	{
		get
		{
			if (Views.Count > 0)
			{
				return Views[0].AutoWrap;
			}
			return false;
		}
	}

	private string RawDir => Path.Combine(Dir, "raw");

	private string RawIndexPath => Path.Combine(Dir, "raw.json");

	private string ExplorePath => Path.Combine(Dir, "explore.json");

	public List<string> Skipped { get; } = new List<string>();

	public static IReadOnlyList<string> KnownFontFormats => FontFormats.Select((IFontFormat f) => f.Name).ToList();

	private string FontsDir => Path.Combine(Dir, "fonts");

	private string FontChoicesPath => Path.Combine(FontsDir, "choices.json");

	private string FontPlansPath => Path.Combine(FontsDir, "plans.json");

	public string? SourceLanguage
	{
		get
		{
			return (string?)Meta["lang_source"];
		}
		set
		{
			Meta["lang_source"] = value;
			SaveMeta();
		}
	}

	public string? TargetLanguage
	{
		get
		{
			return (string?)Meta["lang_target"];
		}
		set
		{
			Meta["lang_target"] = value;
			SaveMeta();
			Touch();
		}
	}

	public LearnedLook? Learned
	{
		get
		{
			try
			{
				return File.Exists(Path.Combine(Dir, "aprendido.json")) ? Load<LearnedLook>("aprendido.json") : null;
			}
			catch (JsonException)
			{
				return null;
			}
		}
	}

	private string DraftsPath => Path.Combine(Dir, "drafts.json");

	private string GlossaryPath => Path.Combine(Dir, "glossary.json");

	private Dictionary<string, HashSet<string>> Drafts
	{
		get
		{
			if (drafts != null)
			{
				return drafts;
			}
			try
			{
				drafts = (File.Exists(DraftsPath) ? (JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(DraftsPath), Json) ?? new Dictionary<string, List<string>>()).ToDictionary((KeyValuePair<string, List<string>> k) => k.Key, (KeyValuePair<string, List<string>> k) => k.Value.ToHashSet()) : new Dictionary<string, HashSet<string>>());
			}
			catch (JsonException)
			{
				drafts = new Dictionary<string, HashSet<string>>();
			}
			return drafts;
		}
	}

	public List<GlossaryEntry> Glossary
	{
		get
		{
			lock (gate)
			{
				if (glossary != null)
				{
					return glossary;
				}
				try
				{
					if (File.Exists(GlossaryPath))
					{
						glossary = JsonSerializer.Deserialize<List<GlossaryEntry>>(File.ReadAllText(GlossaryPath), Json);
					}
				}
				catch (JsonException)
				{
				}
				return glossary ?? (glossary = AutoTranslate.DefaultGlossary(TitleId));
			}
		}
	}

	public uint? OriginalRegionLock => GameSmdh()?.RegionLock;

	public string? ProductCode
	{
		get
		{
			string text = (string?)Meta["product_code"];
			if (text != null)
			{
				if (text.Length <= 0)
				{
					return null;
				}
				return text;
			}
			string text2 = GameSource();
			if (text2 == null)
			{
				return null;
			}
			string text3 = Ctr.ProductCode(text2) ?? "";
			Meta["product_code"] = text3;
			SaveMeta();
			if (text3.Length <= 0)
			{
				return null;
			}
			return text3;
		}
	}

	public string? ProductRegion
	{
		get
		{
			string productCode = ProductCode;
			if (productCode != null && productCode.Length >= 10 && productCode.StartsWith("CTR-"))
			{
				string result;
				switch (productCode[productCode.Length - 1])
				{
				case 'J':
					result = Tr.T("japonés");
					break;
				case 'E':
					result = Tr.T("americano");
					break;
				case 'K':
					result = Tr.T("coreano");
					break;
				case 'C':
					result = Tr.T("chino");
					break;
				case 'W':
					result = Tr.T("taiwanés");
					break;
				case 'A':
					result = Tr.T("sin región");
					break;
				case 'D':
				case 'F':
				case 'H':
				case 'I':
				case 'P':
				case 'S':
				case 'V':
				case 'X':
				case 'Y':
				case 'Z':
					result = Tr.T("europeo");
					break;
				case 'U':
					result = Tr.T("australiano");
					break;
				default:
					result = null;
					break;
				}
				return result;
			}
			return null;
		}
	}

	public bool ForeignRegion
	{
		get
		{
			string productCode = ProductCode;
			if (productCode != null && productCode.Length >= 10 && productCode.StartsWith("CTR-"))
			{
				if ("JEKCW".Contains(productCode[productCode.Length - 1]))
				{
					return true;
				}
			}
			uint? originalRegionLock = OriginalRegionLock;
			if (originalRegionLock.HasValue)
			{
				uint valueOrDefault = originalRegionLock.GetValueOrDefault();
				return (valueOrDefault & 4) == 0;
			}
			return false;
		}
	}

	public string RegionMode
	{
		get
		{
			string text = (string?)Meta["region"];
			if (text == null)
			{
				if (!ForeignRegion)
				{
					return "original";
				}
				text = "free";
			}
			return text;
		}
		set
		{
			Meta["region"] = value;
			SaveMeta();
			Touch();
		}
	}

	public uint? RegionMaskToWrite
	{
		get
		{
			string regionMode = RegionMode;
			string text = regionMode;
			if (!(text == "free"))
			{
				if (text == "original")
				{
					return null;
				}
				return Regions.Any(((string Code, string Name, uint Mask) r) => r.Code == regionMode) ? new uint?(Regions.First(((string Code, string Name, uint Mask) r) => r.Code == regionMode).Mask) : ((uint?)null);
			}
			return 2147483647u;
		}
	}

	public string Locale
	{
		get
		{
			string text = (string?)Meta["locale"];
			if (text == null)
			{
				if (!ForeignRegion)
				{
					return "";
				}
				text = Tr.T("EUR ES");
			}
			return text;
		}
		set
		{
			Meta["locale"] = value.Trim().ToUpperInvariant();
			SaveMeta();
			Touch();
		}
	}

	private string SubsDir => Path.Combine(Dir, "subs");

	public bool AutoBurn { get; set; }

	public static TimeSpan AutoBurnDelay { get; set; } = TimeSpan.FromSeconds(5L);

	public SubtitleStyle SubtitleStyle
	{
		get
		{
			try
			{
				JsonNode jsonNode = Meta["subtitle_style"];
				if (jsonNode != null)
				{
					return jsonNode.Deserialize<SubtitleStyle>(Json) ?? new SubtitleStyle();
				}
			}
			catch
			{
			}
			return new SubtitleStyle();
		}
		set
		{
			Meta["subtitle_style"] = JsonSerializer.SerializeToNode(value, Json);
			SaveMeta();
			Touch();
			foreach (VideoEntry item in Index?.Video ?? new List<VideoEntry>())
			{
				if (HasSubtitles(item.Id))
				{
					BurnSoon(item.Id);
				}
			}
		}
	}

	public event Action<string>? BurnChanged;

	public static string GameName(string? titleId, string? saved)
	{
		if (!Games.TryGetValue(titleId ?? "", out string value))
		{
			if (!OtherGames.TryGetValue(titleId ?? "", out string value2))
			{
				if (string.IsNullOrWhiteSpace(saved))
				{
					return Tr.T("Ace Attorney");
				}
				return saved;
			}
			return value2;
		}
		return value;
	}

	public Project(string id, Progress? p = null)
	{
		Id = id;
		Dir = Path.Combine(ProjectsDir, id);
		lock (opening.GetOrAdd(Path.GetFullPath(Dir), (string _) => new object()))
		{
			Meta = ReadMeta(Dir);
			unmarked = Meta["kiri_format"] == null;
			MigrateFormat();
			Rules.RuleEngine.ActiveGame = (string?)Meta["title_id"];
			string text = Path.Combine(Dir, "romfs_original");
			if (!Directory.Exists(((string?)Meta["romfs"]) ?? "") && Directory.Exists(text))
			{
				Meta["romfs"] = text;
				SaveMeta();
			}
			try
			{
				Texts = Load<Dictionary<string, Dictionary<string, string>>>("texts.json") ?? new Dictionary<string, Dictionary<string, string>>();
			}
			catch (JsonException ex)
			{
				throw new InvalidDataException(Tr.F("No se puede leer «{0}» de este proyecto ({1}). No se ha cambiado nada: haz una copia de la carpeta del proyecto antes de seguir.", "texts.json", ex.Message));
			}
			bool rebuildIndex = false;
			try
			{
				Index = Load<ProjectIndex>("index.json");
			}
			catch (JsonException)
			{
				Index = null;
				rebuildIndex = File.Exists(Path.Combine(Dir, "index.json"));
			}
			if (rebuildIndex || (Index != null && Index.V != IndexVersion))
			{
				// An old project reads the game again to update its lists, without losing your translations.
				ProjectIndex? previous = Index;
				listsBefore = previous;
				try
				{
					BuildIndex((p == null) ? null : ((Progress)((double f, string d) =>
					{
						p(Math.Clamp((f - 0.8) / 0.2, 0.0, 1.0), d);
					})));
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is InvalidOperationException) && previous != null)
				{
					Index = previous;
					IndexNotUpdated = ex.Message;
				}
			}
			SyncKeys();
			FixOldPictures();
		}
	}

	// Once per project: repair 16 colour pictures that were saved by Kiri 1.1.4.
	private void FixOldPictures()
	{
		if (Meta["sd3_order"] != null)
		{
			return;
		}
		try
		{
			string folder = Path.Combine(Dir, "images");
			foreach (string file in Directory.Exists(folder) ? Directory.GetFiles(folder, "*.tex") : Array.Empty<string>())
			{
				byte[]? better = Sd3.FixOldOrder(File.ReadAllBytes(file));
				if (better == null)
				{
					continue;
				}
				string backup = Path.Combine(Dir, "copia-antes-de-migrar", "imagenes");
				Directory.CreateDirectory(backup);
				string copy = Path.Combine(backup, Path.GetFileName(file));
				if (!File.Exists(copy))
				{
					File.Copy(file, copy);
				}
				File.WriteAllBytes(file, better);
			}
			Meta["sd3_order"] = 1;
			SaveMeta();
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
		}
	}

	public string? IndexNotUpdated { get; private set; }

	public const int ProjectFormat = 2;

	private static JsonObject ReadMeta(string dir)
	{
		string path = Path.Combine(dir, "project.json");
		try
		{
			return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
		}
		catch (Exception ex) when (ex is JsonException || ex is InvalidOperationException || ex is NullReferenceException)
		{
			throw new InvalidDataException(Tr.F("No se puede leer «{0}» de este proyecto ({1}). No se ha cambiado nada: haz una copia de la carpeta del proyecto antes de seguir.", "project.json", ex.Message));
		}
	}

	private void MigrateFormat()
	{
		try
		{
			int num = 1;
			try
			{
				num = (int?)Meta["kiri_format"] ?? 1;
			}
			catch
			{
			}
			if (num >= ProjectFormat)
			{
				return;
			}
			string backup = Path.Combine(Dir, "copia-antes-de-migrar", "formato-" + num);
			if (!Directory.Exists(backup))
			{
				Directory.CreateDirectory(backup);
				string[] files = new string[6] { "project.json", "texts.json", "drafts.json", "glossary.json", "aprendido.json", "raw.json" };
				foreach (string name in files)
				{
					string from = Path.Combine(Dir, name);
					if (File.Exists(from))
					{
						File.Copy(from, Path.Combine(backup, name), overwrite: false);
					}
				}
			}
			Meta["kiri_format"] = ProjectFormat;
			SaveMeta();
		}
		catch
		{
		}
	}

	private T? Load<T>(string name) where T : class
	{
		string path = Path.Combine(Dir, name);
		if (!File.Exists(path))
		{
			return null;
		}
		return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json);
	}

	private static void AtomicWrite(string path, string text)
	{
		string text2 = $"{path}.{Guid.NewGuid():N}.tmp";
		File.WriteAllText(text2, text);
		try
		{
			File.Move(text2, path, overwrite: true);
		}
		catch
		{
			try
			{
				File.Delete(text2);
			}
			catch
			{
			}
			throw;
		}
	}

	private static void SaveJson<T>(string path, T data)
	{
		AtomicWrite(path, JsonSerializer.Serialize(data, Json));
	}

	private static string Clip(string? s, int max)
	{
		s = (s ?? "").Trim();
		if (s.Length <= max)
		{
			return s;
		}
		return s.Substring(0, max);
	}

	private void ApplyHomeTitles(Smdh s)
	{
		s.SetTitles(HomeShort, HomeLong);
		s.SetPublisher(Brand.Credit(TranslatedBy, 63));
	}

	public void SaveMeta()
	{
		lock (gate)
		{
			AtomicWrite(Path.Combine(Dir, "project.json"), Meta.ToJsonString(Json));
		}
	}

	public Smdh? GameSmdh()
	{
		try
		{
			if (!File.Exists(IconFile))
			{
				byte[] array = FindSmdh((string?)Meta["cia_source"]) ?? FindSmdh((string?)Meta["source"]);
				if (array == null)
				{
					return null;
				}
				File.WriteAllBytes(IconFile, array);
			}
			return new Smdh(File.ReadAllBytes(IconFile));
		}
		catch
		{
			return null;
		}
	}

	private static byte[]? FindSmdh(string? source)
	{
		if (string.IsNullOrEmpty(source))
		{
			return null;
		}
		try
		{
			if (File.Exists(source))
			{
				return Ctr.ReadExefsFile(source, "icon");
			}
			if (!Directory.Exists(source))
			{
				return null;
			}
			string[] array = new string[2]
			{
				source,
				Path.GetDirectoryName(Path.GetFullPath(source).TrimEnd(new char[2] { '\\', '/' })) ?? source
			};
			foreach (string path in array)
			{
				string[] array2 = new string[3] { "icon.bin", "exefs/icon.bin", "ExeFS/icon.bin" };
				foreach (string path2 in array2)
				{
					string path3 = Path.Combine(path, path2);
					if (File.Exists(path3))
					{
						return File.ReadAllBytes(path3);
					}
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public void Touch()
	{
		if (!Dirty)
		{
			Meta["dirty"] = true;
			SaveMeta();
		}
	}

	private static string Slug(string name)
	{
		string text = Regex.Replace(name, "[^a-zA-Z0-9_-]+", "-").Trim('-').ToLowerInvariant();
		if (text.Length <= 0)
		{
			return "proyecto";
		}
		return text;
	}

	private static (string Id, string Dir) NewDir(string name)
	{
		Directory.CreateDirectory(ProjectsDir);
		string text = Slug(name);
		string value = text;
		int num = 2;
		while (Directory.Exists(Path.Combine(ProjectsDir, text)))
		{
			text = $"{value}-{num}";
			num++;
		}
		string text2 = Path.Combine(ProjectsDir, text);
		Directory.CreateDirectory(text2);
		return (Id: text, Dir: text2);
	}

	private static (string RomFs, string? TitleId) PrepareSource(string dir, string source, Progress? p)
	{
		if (Directory.Exists(source))
		{
			string text = Path.Combine(source, "romfs");
			return (RomFs: Path.GetFullPath(Directory.Exists(text) ? text : source), TitleId: null);
		}
		p?.Invoke(0.0, Tr.T("Leyendo el archivo del juego…"));
		var (romFs, item) = Ctr.OpenRomFs(source);
		using (romFs)
		{
			string text2 = Path.Combine(dir, "romfs_original");
			romFs.Extract(text2, (double f, string name) =>
			{
				p?.Invoke(f * 0.8, Tr.T("Extrayendo ") + name);
			});
			return (RomFs: Path.GetFullPath(text2), TitleId: item);
		}
	}

	public static Project Create(string name, string source, Progress? p)
	{
		var (id, text) = NewDir(name);
		try
		{
			(string RomFs, string? TitleId) tuple2 = PrepareSource(text, source, p);
			string item = tuple2.RomFs;
			string item2 = tuple2.TitleId;
			JsonObject jsonObject = new JsonObject
			{
				["name"] = name,
				["romfs"] = item,
				["source"] = Path.GetFullPath(source),
				["title_id"] = item2 ?? "00040000000F1E00",
				["title_id_guess"] = item2 == null,
				["created"] = (double)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0,
				["uid"] = Guid.NewGuid().ToString("N"),
				["sd3_order"] = 1
			};
			AtomicWrite(Path.Combine(text, "project.json"), jsonObject.ToJsonString(Json));
			Project project = new Project(id);
			Smdh smdh = project.GameSmdh();
			if (smdh != null && !Games.ContainsKey(project.TitleId))
			{
				string text2 = smdh.ShortName().Trim();
				if (text2 != null && text2.Length > 0)
				{
					project.Meta["game"] = text2;
					project.SaveMeta();
				}
			}
			project.BuildIndex(p);
			return project;
		}
		catch
		{
			TryDelete(text);
			throw;
		}
	}

	private static void TryDelete(string d)
	{
		try
		{
			Directory.Delete(d, recursive: true);
		}
		catch
		{
		}
	}

	public static List<string> ListProblems { get; } = new List<string>();

	public static List<ProjectInfo> List()
	{
		List<ProjectInfo> list = new List<ProjectInfo>();
		ListProblems.Clear();
		if (!Directory.Exists(ProjectsDir))
		{
			return list;
		}
		foreach (string item in Directory.GetDirectories(ProjectsDir).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			string path = Path.Combine(item, "project.json");
			if (File.Exists(path))
			{
				try
				{
					JsonObject jsonObject = JsonNode.Parse(File.ReadAllText(path)).AsObject();
					string titleId = (string?)jsonObject["title_id"];
					list.Add(new ProjectInfo(Path.GetFileName(item), ((string?)jsonObject["name"]) ?? "Proyecto", titleId, (string?)jsonObject["uid"], GameName(titleId, (string?)jsonObject["game"]), (string?)jsonObject["save_path"], File.Exists(Path.Combine(item, "icon.smdh")) ? Path.Combine(item, "icon.smdh") : null));
				}
				catch (Exception ex)
					{
						ListProblems.Add(Path.GetFileName(item) + ": " + ex.Message);
					}
			}
		}
		return list;
	}

	public static void Delete(string id)
	{
		TryDelete(Path.Combine(ProjectsDir, Path.GetFileName(id)));
	}

	public static string TextGroup(string path)
	{
		Match match = Regex.Match(path, "_sce(\\d\\d)_");
		if (match.Success)
		{
			int num = int.Parse(match.Groups[1].Value);
			if (num >= 5)
			{
				return Tr.T("Episodio especial");
			}
			return Tr.F("Episodio {0}", num + 1);
		}
		if (!path.Contains("kokoro"))
		{
			return Tr.T("Menús y sistema");
		}
		return "Psicoscopio";
	}

	public static string ImageGroup(string path)
	{
		string text = path.ToLowerInvariant();
		if (text.Contains("evtcut") || text.Contains("event"))
		{
			return Tr.T("Ilustraciones de eventos");
		}
		if (text.Contains("font"))
		{
			return "Fuentes";
		}
		if (text.Contains("menu") || text.Contains("title"))
		{
			return Tr.T("Menús");
		}
		if (text.Contains("kokoro"))
		{
			return "Psicoscopio";
		}
		if (text.Contains("_mg") || text.Contains("3_mg"))
		{
			return "Minijuegos";
		}
		return "Interfaz";
	}

	private static TextEntry MakeText(string aid, IMessages g, string? group = null)
	{
		int pages = g.Sections.Sum((string s) => Gmd.Pages(s).Count());
		return new TextEntry(aid, ShortName(aid).TrimStart('_'), group ?? TextGroup(aid), pages);
	}

	private static ImageEntry MakeSd3(string aid, ITexture t)
	{
		string[] parts = aid.Split('|');
		string file = Path.GetFileNameWithoutExtension(parts[0]);
		string name = string.Join(" › ", parts.Skip(1).Select((string s, int i) => i == 0 ? Path.GetFileNameWithoutExtension(s) : s));
		return new ImageEntry(aid, name.Length == 0 ? file : name, parts.Length > 1 ? file : NinImageGroup(aid), t.Width, t.Height, t.FormatName);
	}

	private static ImageEntry MakeImage(string aid, ITexture t, string? group = null)
	{
		return new ImageEntry(aid, ShortName(aid), group ?? ImageGroup(aid), t.Width, t.Height, t.FormatName);
	}

	private static string ShortName(string aid)
	{
		string text = aid.Split('|')[^1].Split('/')[^1];
		int num = text.LastIndexOf('.');
		if (num > 0)
		{
			text = text.Substring(0, num);
		}
		return text;
	}

	public static string? Language(string aid)
	{
		string[] subArray = aid.Split('|')[0].Split('/')[..^1];
		for (int i = 0; i < subArray.Length; i++)
		{
			string text = subArray[i].ToLowerInvariant();
			(string, string)[] languages = Languages;
			for (int j = 0; j < languages.Length; j++)
			{
				var (pattern, text2) = languages[j];
				if (Regex.IsMatch(text, pattern))
				{
					if (!text.StartsWith("us"))
					{
						return text2;
					}
					return text2 + Tr.T(" (EE. UU.)");
				}
			}
		}
		return null;
	}

	private static string NinTextGroup(string aid)
	{
		string text = Language(aid);
		string[] array = aid.Split('|');
		string text2 = ((array.Length > 1) ? ShortName(array[^2]) : null);
		if (text != null)
		{
			if (text2 == null)
			{
				return text;
			}
			return text + " · " + text2;
		}
		return text2 ?? Folder(aid) ?? "Textos";
	}

	private static string? Folder(string aid)
	{
		string[] array = aid.Split('|')[0].Split('/');
		if (array.Length < 2)
		{
			return null;
		}
		return array[..^1].Select((string s) => Folders3ds.GetValueOrDefault(s)).FirstOrDefault((string s) => s != null) ?? array[0];
	}

	private static string NinImageGroup(string aid)
	{
		string text = Language(aid);
		string text2 = Folder(aid) ?? Tr.T("Imágenes");
		if (aid.Contains("font", StringComparison.OrdinalIgnoreCase))
		{
			text2 = "Fuentes";
		}
		if (text == null)
		{
			return text2;
		}
		return text + " · " + text2;
	}

	private static string NinAudioGroup(string aid)
	{
		string text = aid.ToLowerInvariant();
		string text2 = text.Split('|')[^1].Split('/')[^1];
		string text3;
		if (text.Contains("voice") || text.Contains("_vo_"))
		{
			text3 = "Voces";
		}
		else if (text2.StartsWith("se_") || text.Contains("/se/") || text2.StartsWith("wsd_se"))
		{
			text3 = "Efectos";
		}
		else
		{
			text3 = ((text.Contains("bgm") || text.Contains("/stream/") || text.Contains("strm")) ? Tr.T("Música") : "Otros");
		}
		string text4 = Language(aid) ?? FileLanguage(aid.Split('|')[0]);
		if (text4 == null)
		{
			return text3;
		}
		return text3 + " · " + text4;
	}

	private static string? FileLanguage(string rel)
	{
		string text = Path.GetFileNameWithoutExtension(rel).ToLowerInvariant();
		int num = text.LastIndexOf('_');
		if (num < 0)
		{
			return null;
		}
		string text2 = text;
		int num2 = num;
		string input = text2.Substring(num2, text2.Length - num2);
		(string, string)[] languages = Languages;
		for (num2 = 0; num2 < languages.Length; num2++)
		{
			var (pattern, result) = languages[num2];
			if (Regex.IsMatch(input, pattern))
			{
				return result;
			}
		}
		return null;
	}

	private static string DetectEngine(IReadOnlyCollection<string> files, bool mt, bool nintendo)
	{
		if (mt)
		{
			return "mt";
		}
		if (files.Contains("pack.dat") && files.Contains("pack.inc"))
		{
			return "capcom-pack";
		}
		if (files.Any((string f) => f.EndsWith(".fa", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".xq", StringComparison.OrdinalIgnoreCase)))
		{
			return "level5";
		}
		if (!nintendo)
		{
			return "unknown";
		}
		return "nintendo";
	}

	public void BuildIndex(Progress? p)
	{
		ProjectIndex? oldIndex = Index;
		ProjectIndex idx = new ProjectIndex
		{
			V = IndexVersion
		};
		List<int> list = new List<int>();
		List<int> ninLens = new List<int>();
		byte[] prp = null;
		bool mt = false;
		bool nin = false;
		bool atlus = false;
		List<string> list2 = (from f in Directory.EnumerateFiles(RomFs, "*", SearchOption.AllDirectories)
			select Path.GetRelativePath(RomFs, f).Replace('\\', '/')).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		byte[] array2 = default;
		for (int num = 0; num < list2.Count; num++)
		{
			string text = list2[num];
			p?.Invoke(0.8 + 0.2 * (double)num / (double)Math.Max(1, list2.Count), Tr.T("Indexando ") + text);
			string text2 = text.ToLowerInvariant();
			try
			{
				if (text2.EndsWith(".gmd"))
				{
					Gmd g = new Gmd(ReadFile(text));
					mt = true;
					idx.Texts.Add(MakeText(text, g));
					if (text.Contains("_sce"))
					{
						list.AddRange(LineLengths(g));
					}
					continue;
				}
				if (text2.EndsWith(".tex"))
				{
					idx.Images.Add(MakeImage(text, new Tex(ReadFile(text))));
					mt = true;
					continue;
				}
				if (text2.EndsWith(".arc") && ((ReadOnlySpan<byte>)Peek(text, 4).AsSpan()).SequenceEqual("ARC\0"u8))
				{
					Arc arc = new Arc(ReadFile(text));
					mt = true;
					foreach (Arc.Entry entry in arc.Entries)
					{
						string text3 = text + "|" + entry.Path;
						try
						{
							if (entry.Ext == "gmd")
							{
								idx.Texts.Add(MakeText(text3, new Gmd(entry.Data)));
							}
							else if (entry.Ext == "tex")
							{
								idx.Images.Add(MakeImage(text3, new Tex(entry.Data)));
							}
							else if (entry.Ext == "mca")
							{
								idx.Audio.Add(MakeAudio(text3, new Mca(entry.Data)));
							}
							else if (entry.Ext == "gfd" && Gfd.Is(entry.Data))
							{
								idx.Fonts[text3] = new string(new Gfd(entry.Data).Chars.OrderBy((char c) => c).ToArray());
							}
						}
						catch (InvalidDataException)
						{
						}
					}
					continue;
				}
				if (text2.EndsWith(".mca"))
				{
					idx.Audio.Add(MakeAudio(text, new Mca(ReadFile(text))));
					mt = true;
					continue;
				}
				if (text2.EndsWith(".prp") && text2.Contains("app_table_id_movie"))
				{
					prp = ReadFile(text);
					continue;
				}
				if (text2.EndsWith(".bclim") || text2.EndsWith(".bflim"))
				{
					Visit(text, ReadFile(text), 0);
					continue;
				}
				if (text2.EndsWith(".fpt") && text2.StartsWith("mess/"))
				{
					Visit(text, ReadFile(text), 0);
					continue;
				}
				if (Rules.RuleEngine.WantsFile(text))
				{
					byte[] ruleData = ReadFile(text);
					if (Rules.RuleEngine.OpensForGame(ruleData, text))
					{
						Visit(text, ruleData, 0);
						continue;
					}
				}
				byte[] scriptHead = Peek(text, 5);
				if (scriptHead.Length >= 4 && ((scriptHead[0] == 83 && scriptHead[1] == 67 && scriptHead[2] == 77 && scriptHead[3] == 70) || (scriptHead[0] == 27 && scriptHead[1] == 76 && scriptHead[2] == 117 && scriptHead[3] == 97) || (scriptHead[0] == 70 && scriptHead[1] == 78 && scriptHead[2] == 55 && scriptHead[3] == 67) || (scriptHead[0] == 72 && scriptHead[1] == 67 && scriptHead[2] == 65 && scriptHead[3] == 0) || (scriptHead[0] == 83 && scriptHead[1] == 49 && scriptHead[2] == 52 && scriptHead[3] == 83)))
				{
					Visit(text, ReadFile(text), 0);
					continue;
				}
				bool flag = text2.EndsWith(".bin.lz");
				if (flag)
				{
					byte b = Peek(text, 1)[0];
					bool flag2 = (uint)(b - 16) <= 1u;
					flag = flag2;
				}
				if (!flag)
				{
					goto IL_051a;
				}
				Packed packed = Packed.TryOpen(ReadFile(text));
				if (packed == null)
				{
					goto IL_051a;
				}
				byte[] array = packed.Get(packed.Segment);
				if (!FeMessages.Is(array))
				{
					goto IL_051a;
				}
				FeMessages feMessages = new FeMessages(array);
				nin = true;
				if (feMessages.Sections.Count > 0)
				{
					idx.Texts.Add(MakeText(text + "|" + packed.Segment, feMessages, "Mensajes") with
					{
						Name = text.Split('/')[^1].Split('.')[0]
					});
					ninLens.AddRange(LineLengths(feMessages));
				}
				continue;
				IL_0648:
				int num2;
				if (text2.EndsWith(".lz"))
				{
					array2 = Peek(text, 16);
					num2 = 1;
				}
				else
				{
					num2 = 0;
				}
				flag = (byte)num2 != 0;
				if (flag)
				{
					byte b = array2[0];
					bool flag2 = (((uint)(b - 16) <= 1u || b == 19) ? true : false);
					flag = flag2;
				}
				if (flag && (((ReadOnlySpan<byte>)array2.AsSpan(5)).IndexOf("CGFX"u8) >= 0 || ((ReadOnlySpan<byte>)array2.AsSpan(5)).IndexOf("BCH"u8) >= 0 || ((ReadOnlySpan<byte>)array2.AsSpan(5)).IndexOf("FFNT"u8) >= 0 || ((ReadOnlySpan<byte>)array2.AsSpan(5)).IndexOf("CFNT"u8) >= 0))
				{
					Packed packed2 = Packed.TryOpen(ReadFile(text));
					if (packed2 != null)
					{
						Visit(text + "|" + packed2.Segment, packed2.Get(packed2.Segment), 1);
					}
				}
				else if (IsCpk(text))
				{
					using Cpk cpk = new Cpk(Abs(text));
					foreach (Cpk.Entry entry2 in cpk.Entries)
					{
						long extract = entry2.Extract;
						if (extract > 0 && extract <= 67108864)
						{
							byte[] entryData = cpk.Get(entry2.Path);
							NoteUsm(text + "|" + entry2.Path, entryData);
							Visit(text + "|" + entry2.Path, entryData, 1);
						}
					}
				}
				else if (text2.EndsWith(".cfg.bin") || text2.EndsWith(".gmsg") || text2.EndsWith(".qm") || text2.EndsWith(".mbm") || text2.EndsWith(".mbm2") || text2.EndsWith(".bf") || text2.EndsWith(".bmd") || text2.EndsWith(".tbl") || (text2.Contains("/message/") && Regex.IsMatch(text2, "\\.bin[efgis]$")))
				{
					Visit(text, ReadFile(text), 0);
				}
				else
				{
					if (!text2.EndsWith(".lzs") && !text2.EndsWith(".cmp") && !text2.EndsWith(".txp"))
					{
						goto IL_08f4;
					}
					Packed packed3 = Packed.TryOpen(ReadFile(text));
					if (packed3 == null)
					{
						goto IL_08f4;
					}
					Visit(text + "|" + packed3.Segment, packed3.Get(packed3.Segment), 1);
				}
				continue;
				IL_08f4:
				if (!Container.Named(text) || (text2.EndsWith(".bin") && !FlBin.Looks(Peek(text, 64))) || LooksNintendo(Peek(text, 64)))
				{
					goto IL_09a2;
				}
				Container container = Container.OpenNamed(text, ReadFile(text));
				if (container == null)
				{
					goto IL_09a2;
				}
				nin = true;
				foreach (string path in container.Paths)
				{
					Visit(text + "|" + path, container.Get(path), 1);
				}
				continue;
				IL_09a2:
				string text4 = PairIndex(text, list2);
				if (text4 != null)
				{
					nin = true;
					PairedContainer pairedContainer = new PairedContainer(Paired.Open(text, ReadFile(text4), ReadFile(text)), text4);
					foreach (string path2 in pairedContainer.Paths)
					{
						Visit(text + "|" + path2, pairedContainer.Get(path2), 1);
					}
				}
				else if (!text2.EndsWith(".moflex") && LooksNintendo(Peek(text, 64)))
				{
					Visit(text, ReadFile(text), 0);
				}
				continue;
				IL_05e8:
				if (!text2.EndsWith(".bfnt.lz"))
				{
					goto IL_0648;
				}
				Packed packed4 = Packed.TryOpen(ReadFile(text));
				if (packed4 == null)
				{
					goto IL_0648;
				}
				byte[] array3 = packed4.Get(packed4.Segment);
				if (!FeBfnt.Is(array3))
				{
					goto IL_0648;
				}
				Visit(text + "|" + packed4.Segment, array3, 1);
				continue;
				IL_051a:
				string text5 = CapcomPack.IndexFor(text);
				if (text5 == null || !list2.Contains(text5))
				{
					goto IL_05e8;
				}
				byte[] array4 = ReadFile(text);
				byte[] array5 = ReadFile(text5);
				if (!CapcomPack.Is(array4, array5))
				{
					goto IL_05e8;
				}
				CapcomPack capcomPack = new CapcomPack(array4, array5);
				foreach (CapcomPack.Entry entry3 in capcomPack.Entries)
				{
					if (entry3.Size > 0)
					{
						byte[] array6 = capcomPack.Get(entry3.Name);
						if (Bch.Is(array6))
						{
							Visit(text + "|" + entry3.Name, array6, 1);
						}
					}
				}
			}
			catch (Exception)
			{
			}
		}
		idx.Engine = DetectEngine(list2, mt, nin);
		idx.CtpkTopDown = atlus;
		if (idx.Engine == "level5")
		{
			Level5Groups(idx);
		}
		bool flag3 = idx.Texts.Count == 0;
		bool addTexts = flag3 || idx.Engine != "mt";
		List<string> list3 = new List<string>(list2);
		bool hasCode = false;
		try
		{
			hasCode = ExtractCode() != null;
		}
		catch (Exception)
		{
		}
		if (hasCode)
		{
			list3.Add("@exefs/code");
		}
		if (list3.Count > 0)
		{
			ExploreReport exploreReport = Explorer.Survey(list3, ReadFile, texts: true, (p == null) ? null : ((Progress)((double f, string d) =>
			{
				p(0.99, Tr.T("Buscando textos: ") + d);
			})), ExploreOpen, ExploreSize);
			SaveExplore(exploreReport);
			if (addTexts)
			{
				HashSet<string> known = idx.Texts.Select((TextEntry t) => t.Id).ToHashSet(StringComparer.Ordinal);
				foreach (var (text6, pages) in exploreReport.MessageFiles.Where(((string Id, int Pages) x) => !known.Contains(x.Id)))
				{
					idx.Texts.Add(new TextEntry(text6, DetectedName(text6), Tr.T("Detectado automáticamente (experimental)"), pages));
				}
				foreach (var (text8, foundTexts2) in exploreReport.Texts.Where((KeyValuePair<string, FoundTexts> x) => !known.Contains(x.Key)).OrderBy((KeyValuePair<string, FoundTexts> k) => k.Key, StringComparer.Ordinal))
				{
					FoundTexts merged = MergeDetected(oldIndex, text8, foundTexts2);
					idx.Detected[text8] = merged;
					idx.Texts.Add(new TextEntry(text8, DetectedName(text8), Tr.T("Detectado automáticamente (experimental)"), merged.Strings.Count));
				}
			}
		}
		try
		{
			byte[] array7 = ExtractCode();
			if (array7 != null)
			{
				FoundTexts foundTexts3 = (idx.Detected.ContainsKey("@exefs/code") || idx.Texts.Any((TextEntry t) => t.Id == "@exefs/code")) ? null : TextScan.Find(array7, 0x100000);
				if (foundTexts3 != null)
				{
					List<FoundString> strings = foundTexts3.Strings;
					if (strings != null && strings.Count > 0)
					{
						FoundTexts mergedCode = MergeDetected(oldIndex, "@exefs/code", foundTexts3);
						idx.Detected["@exefs/code"] = mergedCode;
						idx.Texts.Add(new TextEntry("@exefs/code", Tr.T("Ejecutable del juego (code.bin)"), Tr.T("Detectado automáticamente (experimental)"), mergedCode.Strings.Count));
					}
				}
			}
		}
		catch (Exception)
		{
		}
		Dictionary<string, int> dictionary = MovieAudioIds(prp);
		foreach (string item2 in list2.Where((string r) => r.EndsWith(".moflex", StringComparison.OrdinalIgnoreCase)))
		{
			string text9 = Regex.Replace(Path.GetFileNameWithoutExtension(item2), "_(eng|jpn|fra|ger|ita|spa|kor|chn|twn|usa|eur)$", "");
			string text10 = null;
			bool flag4 = false;
			if (dictionary.TryGetValue(text9, out var n) && n >= 100)
			{
				Match sub = Regex.Match(text9, "^gs_0(\\d)(\\d)([1-9])$");
				if (sub.Success)
				{
					text10 = idx.Audio.FirstOrDefault((AudioEntry a) => a.Id.Contains($"/movie/anm{sub.Groups[1].Value}{sub.Groups[2].Value}{(char)(ushort)(97 + sub.Groups[3].Value[0] - 49)}_", StringComparison.Ordinal))?.Id;
				}
				if (text10 == null)
				{
					text10 = (from a in idx.Audio.Where((AudioEntry a) => a.Id.Contains("/movie/anm" + (n - 100).ToString("00"), StringComparison.Ordinal)).OrderBy((AudioEntry a) => a.Id, StringComparer.Ordinal)
						select a.Id).FirstOrDefault();
				}
				flag4 = text10 == null;
			}
			string text11;
			string text12;
			if (idx.Engine == "mt")
			{
				(text11, text12) = VideoName(text9);
			}
			else
			{
				string text13 = LangOf(item2);
				string text14 = ((text13 != null) ? (Tr.T("Vídeos · ") + text13) : Tr.T("Vídeos"));
				text12 = text14;
				text11 = text9;
			}
			double num3 = 0.0;
			try
			{
				Moflex.Container container2 = Moflex.Read(ReadFile(item2));
				num3 = VideoSeconds(container2);
				List<AudioEntry> list4 = SceneTracks(item2, text11, container2);
				idx.Audio.AddRange(list4);
				if (text10 == null)
				{
					text10 = list4.FirstOrDefault()?.Id;
				}
				flag4 |= text10 == null && container2.Descriptors.Any(((int Type, byte[] Body) x) => x.Type == 2);
			}
			catch (Exception)
			{
			}
			if (text10 == null)
			{
				text10 = CompanionAudio(item2, num3, idx.Audio);
			}
			idx.Video.Add(new VideoEntry(item2, text11, text12, text10, Math.Round(num3, 2), (text10 == null) & flag4, VoiceOf(text10, idx.Audio)));
		}
		AddUsmVideos(idx, list2);
		idx.Audio = idx.Audio.OrderBy((AudioEntry a) => Array.IndexOf(AudioGroups, a.Group.Split(" · ")[0])).ThenBy((AudioEntry a) => a.Group, StringComparer.Ordinal).ThenBy((AudioEntry a) => a.Name, StringComparer.Ordinal)
			.ToList();
		if (list.Count == 0)
		{
			list = ninLens;
		}
		list.Sort();
		idx.MaxLine = ((list.Count > 0) ? list[(int)((double)list.Count * 0.995)] : 46);
		idx.Texts = idx.Texts.OrderBy((TextEntry e) =>
		{
			int num4 = Array.IndexOf(GroupOrder, e.Group);
			return (num4 >= 0) ? num4 : 99;
		}).ThenBy((TextEntry e) => e.Group, StringComparer.Ordinal).ThenBy((TextEntry e) => e.Name, StringComparer.Ordinal)
			.ToList();
		idx.Images = idx.Images.OrderBy((ImageEntry e) =>
		{
			int num4 = Array.IndexOf(L5ImageOrder, e.Group);
			if (e.Format.StartsWith("SD3", StringComparison.Ordinal) && !e.Id.Split('|')[^1].Split('.', '~')[0].Any(char.IsLetter) | e.Id.EndsWith("|img", StringComparison.Ordinal))
			{
				return 100;
			}
			return (!(idx.Engine == "level5") || num4 < 0) ? 99 : num4;
		}).ThenBy((ImageEntry e) => e.Group, StringComparer.Ordinal).ThenBy((ImageEntry e) => e.Name, StringComparer.Ordinal)
			.ToList();
		idx.Built = (double)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
		Index = idx;
		textKeys = null;
		try
		{
			idx.LangFolders = DetectLangFolders();
			idx.Texts = idx.Texts.Select((TextEntry t) =>
			{
				if (t.Group == "Mensajes")
				{
					string text15 = LanguageOf(t.Id);
					if (text15 != null)
					{
						return t with
						{
							Group = Tr.T("Mensajes · ") + text15
						};
					}
				}
				return t;
			}).ToList();
		}
		catch (Exception)
		{
		}
		SaveJson(Path.Combine(Dir, "index.json"), idx);
		void Visit(string aid, byte[] data, int depth)
		{
			try
			{
				if (!atlus && (AtlusPack.Is(data) || Stex.Is(data) || Spr3.Is(data) || Mbm.Is(data) || AtlusMsg.Is(data)))
				{
					atlus = true;
				}
				if (Msbt.Is(data) || Xscr.Is(data) || PokeText.Is(data) || T2b.Is(data) || Papa.Is(data) || Gmsg.Is(data) || Qm.Is(data) || Mbm.Is(data) || AtlusMsg.Is(data) || (aid.EndsWith(".tbl", StringComparison.OrdinalIgnoreCase) && AtlusTbl.Is(data)) || (aid.Contains("/Message/", StringComparison.OrdinalIgnoreCase) && DqMsg.Is(data)) || TriAceDmr.Readable(data) || DqFpt.Is(data) || ZMsgPack.Is(data) || Scmf.Is(data) || LuaStrings.Is(data) || Rules.RuleEngine.OpensForGame(data, aid.Split('|')[0]))
				{
					IMessages messages = Messages.Open(data);
					nin = true;
					if (messages.Sections.Count != 0)
					{
						List<TextEntry> texts = idx.Texts;
						TextEntry item;
						if (messages is TriAceDmr triAceDmr)
						{
							item = ((triAceDmr.GlyphCount < 300) ? MakeText(aid, messages, Tr.T("Créditos")) with
							{
								Name = Tr.T("Créditos · ") + Path.GetFileNameWithoutExtension(aid.Split('|')[0])
							} : MakeText(aid, messages, "Mensajes") with
							{
								Name = Tr.T("Mensajes del juego · ") + Path.GetFileNameWithoutExtension(aid.Split('|')[0])
							});
						}
						else
						{
							item = MakeText(aid, messages, NinTextGroup(aid));
							if (messages is Scmf || messages is LuaStrings)
							{
								item = ScriptEntry(item);
							}
						}
						texts.Add(item);
						ninLens.AddRange(LineLengths(messages));
						if (messages is TriAceDmr triAceDmr2)
						{
							idx.Fonts[aid] = new string((from c in triAceDmr2.Chars.Distinct()
								orderby c
								select c).ToArray());
						}
					}
				}
				else if (Sd3.Is(data))
				{
					idx.Images.Add(MakeSd3(aid, new Sd3(data)));
				}
				else if (KonamiRes.TryOpen(data) is KonamiRes res)
				{
					foreach (string leaf in res.Paths)
					{
						idx.Images.Add(MakeSd3(aid + "|" + leaf, new Sd3(res.Get(leaf))));
					}
				}
				else if (Clim.Is(data) || CtpkTexture.Is(data) || Imgc.Is(data) || Cte.Is(data) || Aif.Is(data) || Tmx.Is(data) || OtherTexture(aid, data))
				{
					nin = true;
					ITexture texture = Textures.Open(data);
					if (texture != null)
					{
						idx.Images.Add(MakeImage(aid, texture, NinImageGroup(aid)));
					}
				}
				else if (Bcstm.Is(data))
				{
					nin = true;
					idx.Audio.Add(MakeAudio(aid, new Bcstm(data), NinAudioGroup(aid)));
				}
				else if (Cwav.Is(data))
				{
					nin = true;
					idx.Audio.Add(MakeAudio(aid, new Cwav(data), NinAudioGroup(aid)));
				}
				else if (Hca.Is(data))
				{
					nin = true;
					idx.Audio.Add(MakeAudio(aid, new Hca(data), NinAudioGroup(aid)));
				}
				else if (S14s.Is(data))
				{
					idx.Audio.Add(MakeAudio(aid, new S14s(data), NinAudioGroup(aid)));
				}
				else if (Bcfnt.Is(data))
				{
					nin = true;
					idx.Fonts[aid] = new string(new Bcfnt(data).Chars.OrderBy((char c) => c).ToArray());
				}
				else if (Xf.Is(data))
				{
					idx.Fonts[aid] = new string(new Xf(data).Chars.OrderBy((char c) => c).ToArray());
				}
				else if (Fn7c.Is(data))
				{
					idx.Fonts[aid] = new string(new Fn7c(data).Chars.OrderBy((char c) => c).ToArray());
				}
				else if (FeBfnt.Is(data))
				{
					nin = true;
					idx.Fonts[aid] = new string(new FeBfnt(data).Chars.OrderBy((char c) => c).ToArray());
				}
				else if (depth < 4 && (Container.Looks(data) || Container.Named(aid)))
				{
					Container container3 = Container.OpenNamed(aid, data);
					if (container3 != null)
					{
						nin = true;
						{
							foreach (string path3 in container3.Paths)
							{
								Visit(aid + "|" + path3, container3.Get(path3), depth + 1);
							}
							return;
						}
					}
				}
				else if (depth >= 1 && depth < 5 && data.Length >= 16 && data.Length <= 16777216 && (data[0] == 0x10 || data[0] == 0x11 || data[0] == 0x13))
				{
					Packed? inner = Packed.TryOpen(data);
					if (inner != null)
					{
						Visit(aid + "|" + inner.Segment, inner.Get(inner.Segment), depth + 1);
					}
				}
			}
			catch (Exception)
			{
			}
		}
	}

	private static string[] L5Path(string aid)
	{
		string[] array = aid.Split('|');
		if (array.Length <= 1)
		{
			return Array.Empty<string>();
		}
		return array[1].Split('/');
	}

	private static TextEntry ScriptEntry(TextEntry e)
	{
		string[] seg = e.Id.Split('|')[0].Split('/');
		if (seg.Length < 4)
		{
			return e;
		}
		string name = string.Join(" › ", seg[3..]);
		int dot = name.LastIndexOf('.');
		if (dot > 0)
		{
			name = name.Substring(0, dot);
		}
		return e with
		{
			Group = string.Join(" › ", seg[..3]),
			Name = name
		};
	}

	private static string L5TextGroup(string aid)
	{
		string[] array = L5Path(aid);
		if (array.Length == 0)
		{
			return "Textos";
		}
		if (array[0] == "txt" && array.Length > 3)
		{
			if (L5TextFolders.TryGetValue(array[2], out string value))
			{
				return value;
			}
			if (!int.TryParse(array[2], out var result) || result >= 10)
			{
				return Tr.T("Escenas ") + array[2];
			}
			if (result != 0)
			{
				return Tr.F("Capítulo {0}", result);
			}
			return "Inicio";
		}
		if (array[0] == "res")
		{
			if (!array[^1].Contains("dbg"))
			{
				if (!array[^1].Contains("_sub_"))
				{
					return Tr.T("Menús y sistema");
				}
				return "Minijuegos";
			}
			return Tr.T("Depuración");
		}
		if (array[0] == "mini")
		{
			return "Minijuegos";
		}
		return Tr.T("Otros textos");
	}

	private static string L5Name(string aid)
	{
		string[] array = aid.Split('|');
		string text = ShortName(aid);
		if (array.Length <= 2 || !Regex.IsMatch(text, "^\\d+$"))
		{
			return text;
		}
		return ShortName(string.Join('|', array[..^1])) + " · " + text;
	}

	private static string L5ImageGroup(string aid)
	{
		string[] array = L5Path(aid);
		if (array.Length == 0)
		{
			return Tr.T("Icono y banner");
		}
		return L5ImageFolders.GetValueOrDefault(array[0], Tr.T("Otras imágenes"));
	}

	private static string L5AudioGroup(string aid)
	{
		string text = aid.Split('/')[^1].ToUpperInvariant();
		if (!text.StartsWith("EVT_"))
		{
			if (!text.StartsWith("BGM_") && !text.StartsWith("JNG_"))
			{
				if (!text.StartsWith("MOV_"))
				{
					if (!text.StartsWith("EVS_") && !text.StartsWith("SUR_"))
					{
						return "Otros";
					}
					return "Efectos";
				}
				return Tr.T("Audio de escenas");
			}
			return Tr.T("Música");
		}
		return "Voces";
	}

	private static void Level5Groups(ProjectIndex idx)
	{
		idx.Texts = idx.Texts.Select((TextEntry t) => t with
		{
			Group = L5TextGroup(t.Id)
		}).ToList();
		idx.Images = idx.Images.Select((ImageEntry t) => t with
		{
			Group = L5ImageGroup(t.Id),
			Name = L5Name(t.Id)
		}).ToList();
		idx.Audio = idx.Audio.Select((AudioEntry t) => t with
		{
			Group = L5AudioGroup(t.Id)
		}).ToList();
		List<string> game = idx.Fonts.Keys.Where((string k) => !k.Contains("dbg") && !k.Contains("[jp]")).ToList();
		if (game.Count > 0)
		{
			idx.Fonts = idx.Fonts.Where((KeyValuePair<string, string> f) => game.Contains(f.Key)).ToDictionary();
		}
	}

	private static bool OtherTexture(string aid, byte[] d)
	{
		if (!StingTex.Is(d) && !Rtex.Is(d) && !SuperflatImg.Is(d) && !FixedTex.Is(d) && !KadokawaTex.Is(d) && !NamcoTex.Is(d) && (!aid.EndsWith(".comp", StringComparison.OrdinalIgnoreCase) || !SegaComp.Is(d)))
		{
			if (aid.EndsWith(".osbctr", StringComparison.OrdinalIgnoreCase))
			{
				return Osb.Is(d);
			}
			return false;
		}
		return true;
	}

	private static bool LooksNintendo(byte[] head)
	{
		if (!Msbt.Is(head) && !Bcstm.Is(head) && !Bcfnt.Is(head) && !((ReadOnlySpan<byte>)head.AsSpan()).StartsWith("PAPA"u8) && !Cte.Is(head) && !Aif.Is(head) && !Tmx.Is(head) && !Gfd.Is(head) && !((ReadOnlySpan<byte>)head.AsSpan()).StartsWith("Texture "u8) && !((ReadOnlySpan<byte>)head.AsSpan()).StartsWith("RTEX"u8) && !((ReadOnlySpan<byte>)head.AsSpan()).StartsWith("IMG0"u8) && !FixedTex.Is(head) && !KadokawaTex.Is(head))
		{
			if (Container.Looks(head))
			{
				return !((ReadOnlySpan<byte>)head.AsSpan(0, 4)).SequenceEqual("ARC\0"u8);
			}
			return false;
		}
		return true;
	}

	private byte[] Peek(string rel, int n)
	{
		using FileStream fileStream = File.OpenRead(Abs(rel));
		byte[] array = new byte[Math.Min(n, fileStream.Length)];
		fileStream.ReadExactly(array);
		return array;
	}

	private static AudioEntry MakeAudio(string aid, IAudioClip m, string? ninGroup = null)
	{
		string text = aid.Split('|')[^1].Split('/')[^1];
		int num = text.IndexOf('.');
		if (num > 0)
		{
			text = text.Substring(0, num);
		}
		string text2 = aid.ToLowerInvariant();
		string text3;
		if (text2.Contains("_v_") || text.StartsWith("voice"))
		{
			text3 = "Voces";
		}
		else if (text2.Contains("/data/bgm/") || text.StartsWith("bgm"))
		{
			text3 = Tr.T("Música");
		}
		else if (text2.Contains("/data/movie/") || text.StartsWith("anm") || text.StartsWith("glry"))
		{
			text3 = Tr.T("Audio de escenas");
		}
		else
		{
			text3 = ((text2.Contains("/se/") || text.StartsWith("se")) ? "Efectos" : "Otros");
		}
		if (ninGroup != null)
		{
			text3 = ninGroup;
			text = text.Replace("_i32", "").Replace("_i44", "");
		}
		string name = text;
		Match match = Regex.Match(text, "^([a-z]+)_v_([a-z]+)");
		if (match.Success && Characters.TryGetValue(match.Groups[1].Value, out string value))
		{
			name = value + " · " + (Shouts.TryGetValue(match.Groups[2].Value, out string value2) ? value2 : match.Groups[2].Value);
		}
		return new AudioEntry(aid, name, text3, Math.Round(m.Seconds, 2), m.Channels, m.Loops);
	}

	private static double VideoSeconds(Moflex.Container c)
	{
		byte[] v = c.Descriptors.FirstOrDefault(((int Type, byte[] Body) x) =>
		{
			var (num4, _) = x;
			return ((num4 == 1 || num4 == 3) ? true : false) && x.Body.Length >= 6;
		}).Body;
		if (v == null)
		{
			return 0.0;
		}
		int num = (v[2] << 8) | v[3];
		int num2 = (v[4] << 8) | v[5];
		double num3 = ((num == 0 || num2 == 0) ? 0.0 : ((double)num / (double)num2));
		if ((num3 < 10.0 || num3 > 120.0) ? true : false)
		{
			num3 = 48.0;
		}
		return (double)Enumerable.Count(c.Packets, (Moflex.Packet p) => p.Stream == v[0]) / num3;
	}

	private static string Stem(string aid)
	{
		string text = aid.Split('|')[^1].Split('/')[^1];
		int num = text.IndexOf('.');
		if (num <= 0)
		{
			return text;
		}
		return text.Substring(0, num);
	}

	private static string? VoiceOf(string? companion, IEnumerable<AudioEntry> audio)
	{
		if (companion == null || companion.Contains(".moflex", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		Match m = Regex.Match(Stem(companion), "^(.+)_se$", RegexOptions.IgnoreCase);
		if (!m.Success)
		{
			return null;
		}
		return audio.FirstOrDefault((AudioEntry a) => Regex.IsMatch(Stem(a.Id), "^" + Regex.Escape(m.Groups[1].Value) + "_(voice|vo)$", RegexOptions.IgnoreCase))?.Id;
	}

	private static string? CompanionAudio(string rel, double secs, IEnumerable<AudioEntry> audio)
	{
		string stem = Stem(rel);
		List<int> nums = (from m in Regex.Matches(stem, "\\d+")
			select int.Parse(m.Value)).ToList();
		return (from x in audio.Where((AudioEntry a) => !a.Id.Contains(".moflex", StringComparison.OrdinalIgnoreCase)).Select((AudioEntry a) =>
			{
				string text = Stem(a.Id);
				bool flag = text.Equals(stem, StringComparison.OrdinalIgnoreCase);
				bool flag2 = SceneWord.IsMatch(text.Replace('_', ' ')) || a.Group.StartsWith("Audio de escenas", StringComparison.Ordinal) || (text.StartsWith(stem + "_", StringComparison.OrdinalIgnoreCase) && !VoiceLayer.IsMatch(text));
				double num = ((secs > 0.0 && a.Seconds > 0.0) ? Math.Abs(a.Seconds - secs) : double.MaxValue);
				bool flag3 = ((nums.Count > 0) & flag2) && (from m in Regex.Matches(text, "\\d+")
					select int.Parse(m.Value)).SequenceEqual(nums) && num <= Math.Max(1.0, secs * 0.1);
				return (Id: a.Id, ok: flag | flag3, same: flag, scene: flag2, d: num);
			})
			where x.ok
			orderby x.same descending, x.scene descending, x.d
			select x).ThenBy(((string Id, bool ok, bool same, bool scene, double d) x) => x.Id, StringComparer.Ordinal).FirstOrDefault().Id;
	}

	private List<AudioEntry> SceneTracks(string rel, string scene, Moflex.Container c)
	{
		List<(string Path, int Stream, int Codec, int Rate, int Channels)> tracks = MoflexContainer.Tracks(c);
		return (from a in tracks.Select(((string Path, int Stream, int Codec, int Rate, int Channels) t, int i) =>
			{
				MoflexTrack moflexTrack = new MoflexTrack(MoflexTrack.Pack(t.Codec, t.Channels, t.Rate, (from p in c.Packets
					where p.Stream == t.Stream
					select (Ts: p.Ts, Data: p.Data)).ToList()));
				string name = ((tracks.Count > 1) ? Tr.F("{0} · pista {1}", scene, i + 1) : scene);
				string text = LangOf(rel);
				string text2 = ((text != null) ? (Tr.T("Audio de escenas · ") + text) : Tr.T("Audio de escenas"));
				return new AudioEntry(rel + "|" + t.Path, name, text2, Math.Round(moflexTrack.Seconds, 2), t.Channels, Loop: false);
			})
			where a.Seconds > 0.0
			select a).ToList();
	}

	private static Dictionary<string, int> MovieAudioIds(byte[]? prp)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		if (prp == null)
		{
			return dictionary;
		}
		foreach (Match item in Regex.Matches(Encoding.Latin1.GetString(prp), "(gs_[a-z0-9]+)_jpn\0"))
		{
			int num = item.Index + item.Length;
			if (num + 8 <= prp.Length)
			{
				dictionary[item.Groups[1].Value] = BitConverter.ToInt32(prp, num + 4);
			}
		}
		return dictionary;
	}

	private static (string Name, string Group) VideoName(string key)
	{
		Match match = Regex.Match(key, "^gs_(\\d\\d)_?(\\d\\d)$");
		if (match.Success)
		{
			int num = int.Parse(match.Groups[1].Value);
			int value = int.Parse(match.Groups[2].Value);
			return (Name: Tr.F("Escena {0:00}", value), Group: (num <= 5) ? Tr.F("Episodio {0}", num) : Tr.T("Episodio especial"));
		}
		if (key.StartsWith("gs_op"))
		{
			string item;
			if (!(key == "gs_op"))
			{
				item = Tr.T("Opening episodio ") + key.Substring(5, key.Length - 5).TrimStart('0');
			}
			else
			{
				item = Tr.T("Opening del juego");
			}
			return (Name: item, Group: Tr.T("Openings y ending"));
		}
		if (key.StartsWith("gs_ed"))
		{
			return (Name: "Ending", Group: Tr.T("Openings y ending"));
		}
		return (Name: key, Group: "Otros");
	}

	private static IEnumerable<int> LineLengths(IMessages g)
	{
		return g.Sections.SelectMany((string s) => Gmd.Pages(s).SelectMany(((int Start, int End) sp) =>
		{
			string text = s;
			var (num, _) = sp;
			return from l in Gmd.Visible(text.Substring(num, sp.End - num)).Split("\r\n")
				select l.Length;
		}));
	}

	private string Abs(string rel)
	{
		if (!(rel == "@exefs/code"))
		{
			return Path.Combine(RomFs, rel.Replace('/', Path.DirectorySeparatorChar));
		}
		return CodePath;
	}

	private byte[] ReadFile(string rel)
	{
		return File.ReadAllBytes(Abs(rel));
	}

	private byte[]? ExtractCode()
	{
		if (File.Exists(CodePath))
		{
			return File.ReadAllBytes(CodePath);
		}
		string text = GameSource();
		if (text == null)
		{
			return null;
		}
		try
		{
			byte[] array = Ctr.ReadExefsFile(text, ".code");
			if (array == null)
			{
				return null;
			}
			byte[] array2 = Blz.TryDecompress(array) ?? array;
			File.WriteAllBytes(CodePath, array2);
			return array2;
		}
		catch (Exception ex) when ((ex is IOException || ex is InvalidDataException) ? true : false)
		{
			return null;
		}
	}

	private Container GetArc(string id)
	{
		lock (arcCache)
		{
			if (arcCache.TryGetValue(id, out Container value))
			{
				return value;
			}
		}
		Container container = (IsCpk(id) ? new CpkContainer(new Cpk(Abs(id))) : OpenContainer(id, ReadAsset(id)));
		if ((container is MoflexContainer || container is CsarContainer) ? true : false)
		{
			return container;
		}
		lock (arcCache)
		{
			if (arcCache.Count > 24)
			{
				foreach (string item in arcCache.Keys.Where((string k) => k.Contains('|') || arcCache.Count > 32).ToList())
				{
					arcCache.Remove(item);
				}
			}
			arcCache[id] = container;
			return container;
		}
	}

	private static string? PairIndex(string id, IEnumerable<string> files)
	{
		if (!id.Contains('|'))
		{
			string hi = Paired.IndexFor(id);
			if (hi != null)
			{
				return files.FirstOrDefault((string f) => f.Equals(hi, StringComparison.OrdinalIgnoreCase));
			}
		}
		return null;
	}

	private bool IsCpk(string id)
	{
		if (!id.Contains('|') && id.EndsWith(".cpk", StringComparison.OrdinalIgnoreCase))
		{
			return File.Exists(Abs(id));
		}
		return false;
	}

	public byte[] ReadAsset(string aid)
	{
		int num = aid.LastIndexOf('|');
		if (num >= 0)
		{
			Container arc = GetArc(aid.Substring(0, num));
			int num2 = num + 1;
			return arc.Get(aid.Substring(num2, aid.Length - num2));
		}
		return ReadFile(aid);
	}

	private IMessages GetGmd(string aid)
	{
		lock (gmdCache)
		{
			if (!gmdCache.TryGetValue(aid, out IMessages value))
			{
				if (gmdCache.Count > 64)
				{
					gmdCache.Clear();
				}
				value = (gmdCache[aid] = OpenMessages(aid, ReadAsset(aid)));
			}
			return value;
		}
	}

	public int DoneIn(string aid)
	{
		lock (gate)
		{
			Dictionary<string, string> value;
			return Texts.TryGetValue(aid, out value) ? value.Count : 0;
		}
	}

	public List<PageInfo> TextPages(string aid)
	{
		IMessages gmd = GetGmd(aid);
		Dictionary<string, string> dictionary;
		HashSet<string> hashSet;
		lock (gate)
		{
			dictionary = (Texts.TryGetValue(aid, out Dictionary<string, string> value) ? new Dictionary<string, string>(value) : null);
			hashSet = (Drafts.TryGetValue(aid, out HashSet<string> value2) ? new HashSet<string>(value2) : null);
		}
		List<PageInfo> list = new List<PageInfo>();
		for (int i = 0; i < gmd.Sections.Count; i++)
		{
			string text = gmd.Sections[i];
			int num = 0;
			foreach (var item3 in Gmd.Pages(text))
			{
				int item = item3.Start;
				int item2 = item3.End;
				string text2 = $"{i}:{num++}";
				int num2 = item;
				list.Add(new PageInfo(text2, text.Substring(num2, item2 - num2), (dictionary != null && dictionary.TryGetValue(text2, out var value3)) ? value3 : null, hashSet?.Contains(text2) ?? false));
			}
		}
		return list;
	}

	public void SaveText(string aid, string key, string? text)
	{
		if (!string.IsNullOrEmpty(text))
		{
			(int, int, bool)? tuple = TextRoom(aid, key, text);
			if (tuple.HasValue)
			{
				(int, int, bool) valueOrDefault = tuple.GetValueOrDefault();
				bool shorter = valueOrDefault.Item1 != int.MaxValue && SavedBytes(aid, key) is int before && valueOrDefault.Item1 < before;
				if (valueOrDefault.Item1 > valueOrDefault.Item2 && !valueOrDefault.Item3 && !shorter)
				{
					throw new InvalidOperationException((valueOrDefault.Item1 == int.MaxValue) ? Tr.T("Tiene letras que este texto no puede guardar: no se ha guardado.") : Tr.F("No cabe: ocupa {0} bytes y el original tiene sitio para {1}. Acórtalo (no se ha guardado).", valueOrDefault.Item1, valueOrDefault.Item2));
				}
			}
		}
		lock (gate)
		{
			if (string.IsNullOrEmpty(text))
			{
				if (Texts.TryGetValue(aid, out Dictionary<string, string> value))
				{
					value.Remove(key);
					if (value.Count == 0)
					{
						Texts.Remove(aid);
					}
				}
			}
			else
			{
				if (!Texts.TryGetValue(aid, out Dictionary<string, string> value2))
				{
					value2 = (Texts[aid] = new Dictionary<string, string>());
				}
				value2[key] = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
			}
			SaveJson(Path.Combine(Dir, "texts.json"), Texts);
			ClearDraftLocked(aid, key);
			if (string.IsNullOrEmpty(text) && anchors.TryGetValue(aid, out Dictionary<string, TextAnchor> gone) && gone.Remove(key))
			{
				SaveJson(Path.Combine(Dir, AnchorFile), anchors);
			}
		}
		if (!string.IsNullOrEmpty(text))
		{
			Anchor(aid, key);
			Remember(aid, key);
		}
		else
		{
			lock (gate)
			{
				Forget(aid, key);
			}
		}
		Touch();
	}

	public HashSet<char>? FontChars(string aid)
	{
		if (aid.EndsWith(".dmr", StringComparison.OrdinalIgnoreCase))
		{
			ProjectIndex? index = Index;
			if (index != null && index.Fonts.TryGetValue(aid, out string value))
			{
				HashSet<char> mine = value.ToHashSet();
				mine.UnionWith("\r\n\t");
				Dictionary<char, GlyphArt> dictionary = FontOverride(aid);
				if (dictionary != null)
				{
					mine.UnionWith(dictionary.Keys);
				}
				FontPlan fontPlan = FontPlanOf(aid);
				if ((object)fontPlan != null)
				{
					mine.UnionWith(fontPlan.Add.Where((char c) => FontEdit.CanDraw(c, mine)));
				}
				return mine;
			}
		}
		ProjectIndex? index2 = Index;
		List<KeyValuePair<string, string>> list = ((index2 != null) ? index2.Fonts.Where((KeyValuePair<string, string> f) => !f.Key.EndsWith(".gfd", StringComparison.OrdinalIgnoreCase)).ToList() : null);
		if (list == null || list.Count == 0)
		{
			return null;
		}
		string lang = Language(aid) ?? "";
		lock (fontCache)
		{
			if (fontCache.TryGetValue(lang, out HashSet<char> value2))
			{
				return value2;
			}
			List<KeyValuePair<string, string>> list2 = list.Where((KeyValuePair<string, string> f) => (Language(f.Key) ?? "") == lang).ToList();
			if (list2.Count == 0)
			{
				list2 = list.Where((KeyValuePair<string, string> f) => Language(f.Key) == null).ToList();
			}
			if (list2.Count == 0)
			{
				list2 = list.ToList();
			}
			value2 = list2.SelectMany((KeyValuePair<string, string> f) =>
			{
				byte[] array = RawData(f.Key);
				return (array == null) ? ((IEnumerable<char>)f.Value) : (Bcfnt.Is(array) ? ((IEnumerable<char>)new Bcfnt(array).Chars) : (Fn7c.Is(array) ? ((IEnumerable<char>)new Fn7c(array).Chars) : ((IEnumerable<char>)f.Value)));
			}).ToHashSet();
			value2.UnionWith("\r\n\t");
			return fontCache[lang] = value2;
		}
	}

	public string? FontWarning()
	{
		if (Index == null || Index.Fonts.Count == 0)
		{
			return null;
		}
		List<TextEntry> list = Index.Texts.Where((TextEntry t) => !Index.Detected.ContainsKey(t.Id)).ToList();
		List<TextEntry> source = ((list.Count > 0) ? list : Index.Texts);
		TextEntry textEntry = source.FirstOrDefault((TextEntry t) => (Language(t.Id) ?? "").StartsWith("Español")) ?? source.FirstOrDefault();
		if (textEntry == null)
		{
			return null;
		}
		List<char> list2 = Unsupported(textEntry.Id, Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿"));
		if (list2.Count == 0)
		{
			List<string> list3 = ThinGfdFonts();
			if (list3 != null && list3.Count > 0)
			{
				return Tr.T("Algunas fuentes del juego (") + string.Join(", ", list3.Take(4)) + ((list3.Count > 4) ? "…" : "") + Tr.T(") no tienen ñ, tildes, ¿ o ¡: esas letras saldrían en blanco en los textos que las usen. Pulsa «Añadir letras a la fuente» para dibujarlas con el estilo del juego.");
			}
		}
		if (list2.Count != 0)
		{
			return Tr.T("La fuente del juego no tiene ") + string.Join(" ", list2) + Tr.T(": esas letras saldrán en blanco.") + (CanAddSpanishLetters() ? Tr.T(" Pulsa «Añadir letras a la fuente» para dibujarlas con el estilo del juego.") : Tr.T(" Usa otras (p. ej. sin tilde)."));
		}
		return null;
	}

	public List<string> ThinGfdFonts()
	{
		ProjectIndex? index = Index;
		return ((index != null) ? (from f in index.Fonts
			where f.Key.EndsWith(".gfd", StringComparison.OrdinalIgnoreCase) && !RawModified(f.Key)
			where Gfd.ForText(f.Value.ToHashSet()) && Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿").Any((char c) => FontEdit.CanDraw(c, f.Value.ToHashSet()))
			select Path.GetFileNameWithoutExtension(f.Key.Split('|')[^1])).Distinct().ToList() : null) ?? new List<string>();
	}

	public bool CanAddSpanishLetters()
	{
		ProjectIndex? index = Index;
		if (index == null)
		{
			return false;
		}
		return index.Fonts.Any((KeyValuePair<string, string> f) => !RawModified(f.Key) && Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿").Any((char c) => FontEdit.CanDraw(c, f.Value.ToHashSet())) && (!f.Key.EndsWith(".gfd", StringComparison.OrdinalIgnoreCase) || Gfd.ForText(f.Value.ToHashSet())));
	}

	public (int Fonts, string Letters, List<string> Problems) AddSpanishLetters(Progress? p = null)
	{
		int num = 0;
		int num2 = 0;
		SortedSet<char> sortedSet = new SortedSet<char>();
		List<string> list = new List<string>();
		List<string> list2 = Index?.Fonts.Keys.ToList() ?? new List<string>();
		foreach (string item in list2)
		{
			p?.Invoke((double)num2++ / (double)Math.Max(1, list2.Count), Tr.T("Fuente ") + item);
			try
			{
				if (item.EndsWith(".gfd", StringComparison.OrdinalIgnoreCase))
				{
					ProjectIndex? index = Index;
					if (index != null && index.Fonts.TryGetValue(item, out string value) && Gfd.ForText(value.ToHashSet()))
					{
						List<char> list3 = AddGfdLetters(item);
						if (list3.Count > 0)
						{
							sortedSet.UnionWith(list3);
							num++;
						}
					}
				}
				else
				{
					if (item.EndsWith(".dmr", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					byte[] fontBytes = RawData(item) ?? ReadAsset(item);
					if (Fn7c.Is(fontBytes))
					{
						Fn7c fn7c = new Fn7c(fontBytes);
						List<char> fnAdded = fn7c.Editable ? fn7c.Add(Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿")) : new List<char>();
						if (fnAdded.Count != 0)
						{
							SetRawNoTouch(item, fn7c.Build());
							sortedSet.UnionWith(fnAdded);
							num++;
						}
						continue;
					}
					FontEdit fontEdit = new FontEdit(fontBytes);
					if (fontEdit.Missing(Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿")).Count != 0)
					{
						List<char> list4 = fontEdit.Add(Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿"));
						if (list4.Count != 0)
						{
							SetRawNoTouch(item, fontEdit.Build());
							sortedSet.UnionWith(list4);
							num++;
						}
					}
					continue;
				}
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException) ? true : false)
			{
				list.Add(item + ": " + ex.Message);
			}
		}
		lock (fontCache)
		{
			fontCache.Clear();
		}
		if (num > 0)
		{
			Touch();
		}
		return (Fonts: num, Letters: new string(sortedSet.ToArray()), Problems: list);
	}

	private List<char> AddGfdLetters(string aid, string chars = "ñÑáéíóúÁÉÍÓÚüÜ¡¿")
	{
		byte[] gfd = RawData(aid) ?? ReadAsset(aid);
		(string?[] Ids, Tex?[] Texs) tuple = GfdTextures(aid, new Gfd(gfd));
		string[] item = tuple.Ids;
		Tex[] item2 = tuple.Texs;
		List<char> list = Gfd.AddLetters(ref gfd, item2, chars, out Dictionary<int, byte[]> changedTextures);
		if (list.Count == 0)
		{
			return list;
		}
		SetRawNoTouch(aid, gfd);
		foreach (var (num2, data) in changedTextures)
		{
			SetRawNoTouch(item[num2], data);
		}
		return list;
	}

	private (string?[] Ids, Tex?[] Texs) GfdTextures(string aid, Gfd font)
	{
		int num = aid.LastIndexOf('|');
		if (num < 0)
		{
			throw new InvalidDataException(Tr.T("Fuente GFD fuera de un archivo .arc"));
		}
		string text = aid.Substring(0, num);
		int num2 = num + 1;
		string text2 = aid.Substring(num2, aid.Length - num2);
		string dir = (text2.Contains('/') ? text2.Substring(0, text2.LastIndexOf('/') + 1) : "");
		IReadOnlyList<string> paths = GetArc(text).Paths;
		string[] array = new string[font.Textures];
		Tex[] array2 = new Tex[font.Textures];
		int t;
		for (t = 0; t < font.Textures; t++)
		{
			string text3 = paths.FirstOrDefault((string x) => x.StartsWith($"{dir}{font.TextureStem}_{t:00}", StringComparison.OrdinalIgnoreCase) && x.EndsWith(".tex", StringComparison.OrdinalIgnoreCase));
			if (text3 != null)
			{
				array[t] = text + "|" + text3;
				array2[t] = new Tex(RawData(array[t]) ?? ReadAsset(array[t]));
			}
		}
		if (array2.All((Tex tex) => tex == null))
		{
			throw new InvalidDataException(Tr.T("No se encuentran las texturas de «") + font.TextureStem + "»");
		}
		return (Ids: array, Texs: array2);
	}

	public List<char> Unsupported(string aid, string text, string? key = null)
	{
		var (first, second) = Missing(aid, text, key);
		return (from c in first.Union(second).Distinct()
			orderby c
			select c).ToList();
	}

	public (List<char> Encoding, List<char> Font) Missing(string aid, string text, string? key = null)
	{
		HashSet<char> chars = FontChars(aid);
		ProjectIndex? index = Index;
		if (index != null && index.Detected.TryGetValue(aid, out FoundTexts value))
		{
			string enc;
			if (key != null && int.TryParse(key.Split(':')[0], out var result) && result >= 0 && result < value.Strings.Count)
			{
				enc = value.Strings[result].Enc;
			}
			else
			{
				enc = (value.Strings.Any((FoundString s) => s.Enc == "sjis") ? "sjis" : "utf8");
			}
			return (Encoding: DetectedText.Unencodable(text, enc), Font: NotInFont());
		}
		if (chars == null)
		{
			return (Encoding: new List<char>(), Font: TextCodec.Unsupported(text));
		}
		return (Encoding: (Engine == "level5" && aid.EndsWith(".xs", StringComparison.OrdinalIgnoreCase)) ? (from c in (from c in Msbt.Visible(text)
				where !Xscr.CanEncode(c)
				select c).Distinct()
			orderby c
			select c).ToList() : new List<char>(), Font: NotInFont());
		List<char> NotInFont()
		{
			if (chars != null)
			{
				return (from c in (from c in Msbt.Visible(text)
						where ((c != '\n' && c != '\r') || 1 == 0) && !chars.Contains(c)
						select c).Distinct()
					orderby c
					select c).ToList();
			}
			return new List<char>();
		}
	}

	public bool IsDebugFile(string aid)
	{
		bool flag = aid == "@exefs/code";
		if (flag)
		{
			string engine = Engine;
			bool flag2 = ((engine == "mt" || engine == "capcom-pack") ? true : false);
			flag = flag2;
		}
		return flag;
	}

	public string? PrimaryFont()
	{
		lock (boxFiles)
		{
			if (primaryKnown)
			{
				return primaryFont;
			}
			primaryKnown = true;
			ProjectIndex? index = Index;
			primaryFont = ((index != null) ? (from f in index.Fonts
				where !f.Key.EndsWith(".dmr", StringComparison.OrdinalIgnoreCase)
				orderby f.Value.Length descending
				select f.Key).FirstOrDefault() : null);
			return primaryFont;
		}
	}

	public bool CanGameView(string aid)
	{
		if (!aid.EndsWith(".dmr", StringComparison.OrdinalIgnoreCase))
		{
			if (Views.Count > 1)
			{
				return PrimaryFont() != null;
			}
			return false;
		}
		return true;
	}

	private (byte[] Rgba, int W, int H, int Max, string Kind)? GameViewPrimary(string text)
	{
		string text2 = PrimaryFont();
		if (text2 == null)
		{
			return null;
		}
		try
		{
			string text3 = Regex.Replace(text.Split("<$k>")[0], "<[^<>]*>", "").Replace("\r\n", "\n");
			if (AutoWraps)
			{
				text3 = WrapToBox(text2, text3, 44, 60);
			}
			(byte[], int, int)? tuple = FontSample(text2, text3, 4000);
			if (tuple.HasValue)
			{
				(byte[], int, int) valueOrDefault = tuple.GetValueOrDefault();
				byte[] array = new byte[valueOrDefault.Item1.Length];
				for (int i = 0; i < array.Length; i += 4)
				{
					if (valueOrDefault.Item1[i + 3] != 0)
					{
						int num = i;
						int num2 = i + 1;
						byte b;
						array[i + 2] = (b = byte.MaxValue);
						array[num] = (array[num2] = b);
						array[i + 3] = valueOrDefault.Item1[i + 3];
					}
				}
				return (array, valueOrDefault.Item2, valueOrDefault.Item3, valueOrDefault.Item2 + 2, "cuadro");
			}
			return null;
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is KeyNotFoundException || ex is InvalidOperationException) ? true : false)
		{
			return null;
		}
	}

	public List<string>? WrapLines(string text, int letters = 44)
	{
		string text2 = PrimaryFont();
		if (text2 == null)
		{
			return null;
		}
		try
		{
			return WrapAll(text2, text.Replace("\r\n", "\n"), letters);
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is KeyNotFoundException || ex is InvalidOperationException) ? true : false)
		{
			return null;
		}
	}

	private List<string> WrapAll(string font, string text, int letters)
	{
		int num = Width(new string('n', letters));
		List<string> list = new List<string>();
		string[] array = text.Split('\n');
		foreach (string obj in array)
		{
			string text2 = "";
			string[] array2 = obj.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			foreach (string text3 in array2)
			{
				string text4 = ((text2.Length == 0) ? text3 : (text2 + " " + text3));
				if (num > 0 && text2.Length > 0 && Width(text4) > num)
				{
					list.Add(text2);
					text2 = text3;
				}
				else
				{
					text2 = text4;
				}
			}
			list.Add(text2);
		}
		return list;
		int Width(string t)
		{
			return FontSample(font, t, 4000)?.W ?? 0;
		}
	}

	private string WrapToBox(string font, string text, int letters, int lines)
	{
		return string.Join("\n", WrapAll(font, text, letters).Take(lines));
	}

	public (List<int> Widths, int Max, string Kind)? TextBox(string aid, string key, string text)
	{
		if (!aid.EndsWith(".dmr", StringComparison.OrdinalIgnoreCase) || !int.TryParse(key.Split(':')[0], out var result))
		{
			return null;
		}
		try
		{
			TriAceDmr value;
			lock (boxFiles)
			{
				if (!boxFiles.TryGetValue(aid, out value))
				{
					value = (boxFiles[aid] = new TriAceDmr(ReadAsset(aid)));
				}
				value.Override = FontOverride(aid);
			}
			(int, string)? tuple = value.BoxOf(result);
			(List<int>, int, string)? result2;
			if (tuple.HasValue)
			{
				(int, string) valueOrDefault = tuple.GetValueOrDefault();
				result2 = (value.LineWidths(text), valueOrDefault.Item1, valueOrDefault.Item2);
			}
			else
			{
				result2 = null;
			}
			return result2;
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException) ? true : false)
		{
			return null;
		}
	}

	public (byte[] Rgba, int W, int H, int Max, string Kind)? GameView(string aid, string key, string text)
	{
		if (!aid.EndsWith(".dmr", StringComparison.OrdinalIgnoreCase))
		{
			return GameViewPrimary(text);
		}
		(List<int>, int, string)? tuple = TextBox(aid, key, text);
		if (tuple.HasValue)
		{
			(List<int>, int, string) valueOrDefault = tuple.GetValueOrDefault();
			try
			{
				string text2 = Gmd.Visible(text).Replace("\r\n", "\n");
				(byte[], int, int)? tuple2 = FontSample(aid, text2, 4000);
				if (tuple2.HasValue)
				{
					(byte[], int, int) valueOrDefault2 = tuple2.GetValueOrDefault();
					int num = Math.Max(valueOrDefault2.Item2, valueOrDefault.Item2 + 2);
					int item = valueOrDefault2.Item3;
					byte[] array = new byte[num * item * 4];
					for (int i = 0; i < item; i++)
					{
						for (int j = 0; j < valueOrDefault2.Item2; j++)
						{
							int num2 = (i * valueOrDefault2.Item2 + j) * 4;
							int num3 = (i * num + j) * 4;
							if (valueOrDefault2.Item1[num2 + 3] != 0)
							{
								bool flag = j >= valueOrDefault.Item2;
								array[num3] = byte.MaxValue;
								array[num3 + 1] = (byte)(flag ? 90u : 255u);
								array[num3 + 2] = (byte)(flag ? 90u : 255u);
								array[num3 + 3] = valueOrDefault2.Item1[num2 + 3];
							}
						}
					}
					for (int k = 0; k < item; k++)
					{
						int num4 = (k * num + valueOrDefault.Item2) * 4;
						if (array[num4 + 3] == 0)
						{
							array[num4] = byte.MaxValue;
							array[num4 + 1] = 80;
							array[num4 + 2] = 80;
							array[num4 + 3] = 110;
						}
					}
					return (array, num, item, valueOrDefault.Item2, valueOrDefault.Item3);
				}
				return null;
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is KeyNotFoundException || ex is InvalidOperationException) ? true : false)
			{
				return null;
			}
		}
		return null;
	}

	private IReadOnlyList<ViewStyle> BuildViewList()
	{
		IReadOnlyList<ViewStyle> readOnlyList = ViewStyles.For(TitleId, Game);
		if (readOnlyList.Count == 1 && readOnlyList[0].IsDefault)
		{
			LearnedLook learned = Learned;
			if ((object)learned != null)
			{
				return Compat.One<ViewStyle>(ViewStyles.Ace with
				{
					Name = Tr.T("Diálogo"),
					Info = Tr.T("Aprendido de capturas del propio juego en el emulador"),
					SceneFrom = learned.SceneFrom,
					SceneTo = learned.SceneTo,
					Floor = false,
					BoxFill = learned.Fill,
					BoxBorder = learned.Border,
					TextColor = learned.Text,
					BoxHeight = learned.BoxHeight,
					Lines = learned.Lines
				});
			}
			try
			{
				(string, string, string)? tuple = UiLearner.Learn(this);
				if (tuple.HasValue)
				{
					(string, string, string) valueOrDefault = tuple.GetValueOrDefault();
					ViewStyle viewStyle = ViewStyles.Ace with
					{
						Name = Tr.T("Diálogo"),
						Info = Tr.F("Colores aprendidos de las texturas del propio juego (relleno {0}, borde {1})", valueOrDefault.Item1, valueOrDefault.Item2),
						SceneFrom = "#3A3A44",
						SceneTo = "#14141A",
						Floor = false
					};
					viewStyle = viewStyle with { BoxFill = valueOrDefault.Item1, BoxBorder = valueOrDefault.Item2, TextColor = valueOrDefault.Item3 };
					return Compat.One<ViewStyle>(viewStyle);
				}
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is KeyNotFoundException) ? true : false)
			{
			}
		}
		return readOnlyList;
	}

	public int ViewIndexOf(string aid, string key, string? original = null)
	{
		if (Views.Count >= 2 && !aid.EndsWith(".dmr", StringComparison.OrdinalIgnoreCase) && original != null)
		{
			return Math.Min(ViewStyles.ByShape(original), Views.Count - 1);
		}
		if (Views.Count < 2 || !aid.EndsWith(".dmr", StringComparison.OrdinalIgnoreCase) || !int.TryParse(key.Split(':')[0], out var result))
		{
			return 0;
		}
		try
		{
			TriAceDmr value;
			lock (boxFiles)
			{
				if (!boxFiles.TryGetValue(aid, out value))
				{
					value = (boxFiles[aid] = new TriAceDmr(ReadAsset(aid)));
				}
			}
			return Math.Min(value.ViewKind(result), Views.Count - 1);
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException) ? true : false)
		{
			return 0;
		}
	}

	public bool IsCharacterTable(string aid, string original)
	{
		if (aid.EndsWith(".dmr", StringComparison.OrdinalIgnoreCase))
		{
			return AutoTranslate.IsCharacterTable(original);
		}
		return false;
	}

	public bool IsDebugText(string aid, string original)
	{
		if (IsDebugFile(aid))
		{
			return true;
		}
		if (aid.EndsWith(".dmr", StringComparison.OrdinalIgnoreCase))
		{
			return original.Length == 1;
		}
		ProjectIndex? index = Index;
		if (index == null || !index.Detected.ContainsKey(aid))
		{
			return false;
		}
		string text = Msbt.Visible(original).Trim();
		if (text.Length == 0 || text.Contains(' '))
		{
			return false;
		}
		if ((!Regex.IsMatch(text, "^[A-Za-z_][A-Za-z0-9_]*$") || (!text.Contains('_') && !Regex.IsMatch(text, "[a-z][A-Z]") && !text.All((char c) => !char.IsLower(c)))) && !Regex.IsMatch(text, "\\.(cpp|c|h|hpp|lua|xml)$", RegexOptions.IgnoreCase) && !text.Contains("::"))
		{
			return Regex.IsMatch(text, "%[0-9.]*[dsxfu]");
		}
		return true;
	}

	public string? FitSuggestion(string aid, string key, string text)
	{
		(int, int, bool)? tuple = TextRoom(aid, key, text);
		if (tuple.HasValue)
		{
			(int, int, bool) valueOrDefault = tuple.GetValueOrDefault();
			if (!valueOrDefault.Item3 && valueOrDefault.Item1 > valueOrDefault.Item2)
			{
				string tidy = Regex.Replace(text, " {2,}", " ").Trim();
				if (tidy != text && Fits(tidy))
				{
					return tidy;
				}
				List<int> list = (from i in Enumerable.Range(0, tidy.Length)
					where Plain(tidy[i]) != tidy[i].ToString()
					select i).ToList();
				for (int num = 1; num <= list.Count; num++)
				{
					StringBuilder stringBuilder = new StringBuilder(tidy);
					foreach (int item in list.Take(num))
					{
						stringBuilder[item] = Plain(tidy[item])[0];
					}
					if (Fits(stringBuilder.ToString()))
					{
						return stringBuilder.ToString();
					}
				}
				List<string> list2 = text.Split(' ').ToList();
				for (int num2 = list2.Count - 1; num2 >= 0; num2--)
				{
					for (int num3 = list2[num2].Length - 1; num3 >= 3; num3--)
					{
						List<string> list3 = list2.ToList();
						list3[num2] = list2[num2].Substring(0, num3) + ".";
						string text2 = string.Join(' ', list3);
						if (Fits(text2))
						{
							return text2;
						}
					}
					if (list2[num2].Length > 4)
					{
						list2[num2] = list2[num2].Substring(0, 3) + ".";
					}
				}
				return null;
			}
		}
		return null;
		bool Fits(string t)
		{
			(int, int, bool)? tuple2 = TextRoom(aid, key, t);
			if (tuple2.HasValue)
			{
				(int, int, bool) valueOrDefault2 = tuple2.GetValueOrDefault();
				return valueOrDefault2.Item1 <= valueOrDefault2.Item2;
			}
			return false;
		}
		static string Plain(char c)
		{
			return new string((from x in c.ToString().Normalize(NormalizationForm.FormD)
				where CharUnicodeInfo.GetUnicodeCategory(x) != UnicodeCategory.NonSpacingMark
				select x).ToArray());
		}
	}

	public List<SearchHit> Search(string q, int limit = 200)
	{
		q = q.ToLowerInvariant();
		List<SearchHit> list = new List<SearchHit>();
		foreach (TextEntry text in Index.Texts)
		{
			foreach (PageInfo item in TextPages(text.Id))
			{
				if (Gmd.Visible(item.Original).ToLowerInvariant().Contains(q) || Gmd.Visible(item.Translation ?? "").ToLowerInvariant().Contains(q))
				{
					list.Add(new SearchHit(text.Id, text.Name, item.Key, item.Original, item.Translation));
					if (list.Count >= limit)
					{
						return list;
					}
				}
			}
		}
		return list;
	}

	public byte[] BuiltGmd(string aid, bool credits = false)
	{
		return TranslatedMessages(aid, credits).Build();
	}

	private IMessages TranslatedMessages(string aid, bool credits = false)
	{
		IMessages messages = OpenMessages(aid, ReadAsset(aid));
		Dictionary<string, string> dictionary;
		lock (gate)
		{
			dictionary = (Texts.TryGetValue(aid, out Dictionary<string, string> value) ? new Dictionary<string, string>(value) : null);
		}
		int num = 0;
		while (dictionary != null && num < messages.Sections.Count)
		{
			string text = messages.Sections[num];
			List<(int, int)> list = Gmd.Pages(text).ToList();
			for (int num2 = list.Count - 1; num2 >= 0; num2--)
			{
				if (dictionary.TryGetValue($"{num}:{num2}", out var value2))
				{
					string text2 = text.Substring(0, list[num2].Item1);
					string text3 = value2;
					string text4 = text;
					int item = list[num2].Item2;
					text = text2 + text3 + text4.Substring(item, text4.Length - item);
				}
			}
			messages.Sections[num] = text;
			num++;
		}
		if (messages is DetectedText g)
		{
			List<int> bad = g.Unfitting(messages.Sections);
			if (bad.Count > 0 && g.Fixed && !LeaveUnfitting)
			{
				throw new InvalidDataException(Tr.F("{0}: {1} traducciones no caben en su sitio (la primera: «{2}»). Míralas en Textos con el filtro «No caben».", DetectedName(aid), bad.Count, Short(g.FromSection(bad[0], messages.Sections[bad[0]]))));
			}
			if (bad.Count > 0)
			{
				string[] originals = ((DetectedText)OpenMessages(aid, ReadAsset(aid))).Sections.ToArray();
				foreach (int i in bad)
				{
					messages.Sections[i] = originals[i];
					lock (gate)
					{
						Skipped.Add($"{DetectedName(aid)} [{i}:0]");
					}
				}
			}
		}
		static string Short(string s)
		{
			return (s.Length <= 40) ? s : (s.Substring(0, 40) + "…");
		}
		if (credits && IsCreditText(aid))
		{
			int num3 = messages.Sections.FindLastIndex((string s) => Gmd.Pages(s).Any());
			if (num3 >= 0)
			{
				messages.Sections[num3] = messages.Sections[num3].TrimEnd(new char[3] { '\r', '\n', ' ' }) + "\r\n\r\n" + CreditLine;
			}
		}
		if (messages is TriAceDmr triAceDmr)
		{
			triAceDmr.Override = FontOverride(aid);
			triAceDmr.Remove = FontPlanOf(aid)?.Remove ?? "";
		}
		return messages;
	}

	public static bool IsCreditText(string aid)
	{
		return aid.Split('|')[^1].Split('/')[^1].StartsWith("CreditScrText", StringComparison.OrdinalIgnoreCase);
	}

	public List<string> CreditTextIds()
	{
		return (from t in Index.Texts
			where IsCreditText(t.Id)
			select t.Id).ToList();
	}

	public byte[] CreditsFileData()
	{
		string value = Convert.ToHexString(Brand.Fingerprint(Uid, TranslatedBy));
		string s = Tr.F("{0}\r\n\r\nProyecto: {1}\r\nJuego: {2} ({3})\r\nFecha: {4:yyyy-MM-dd}\r\nHecho con el programa {5} · {6}\r\nID: {7}\r\n", CreditLine, Name, Game, TitleId, DateTime.Now, Brand.App, Brand.Channel, value);
		return Encoding.UTF8.GetBytes(s);
	}

	private Dictionary<string, string> RawIndex()
	{
		lock (gate)
		{
			return File.Exists(RawIndexPath) ? (JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(RawIndexPath), Json) ?? new Dictionary<string, string>()) : new Dictionary<string, string>();
		}
	}

	public List<string> ModifiedRaw()
	{
		return RawIndex().Keys.OrderBy((string k) => k, StringComparer.Ordinal).ToList();
	}

	public bool RawModified(string aid)
	{
		return RawIndex().ContainsKey(aid);
	}

	public byte[]? RawData(string aid)
	{
		if (!RawIndex().TryGetValue(aid, out string value))
		{
			return null;
		}
		return File.ReadAllBytes(Path.Combine(RawDir, value));
	}

	public void SetRaw(string aid, byte[] data)
	{
		SetRawNoTouch(aid, data);
		Touch();
	}

	private void SetRawNoTouch(string aid, byte[] data)
	{
		lock (gate)
		{
			Dictionary<string, string> dictionary = RawIndex();
			string text = Regex.Replace(aid, "[^a-zA-Z0-9_.-]+", "_") + ".bin";
			Directory.CreateDirectory(RawDir);
			File.WriteAllBytes(Path.Combine(RawDir, text), data);
			dictionary[aid] = text;
			SaveJson(RawIndexPath, dictionary);
		}
	}

	public void RevertRaw(string aid)
	{
		Dictionary<string, string> dictionary = RawIndex();
		if (dictionary.Remove(aid, out var value))
		{
			try
			{
				File.Delete(Path.Combine(RawDir, value));
			}
			catch
			{
			}
			lock (gate)
			{
				SaveJson(RawIndexPath, dictionary);
			}
			Touch();
		}
	}

	public bool VideoModified(string id)
	{
		return RawModified(id);
	}

	public Video.MoflexResult SubtitleVideoInGame(string id, string subtitles, Progress? p, bool background = false)
	{
		string text = Path.Combine(Path.GetTempPath(), "turnabout_" + Guid.NewGuid().ToString("N") + ".moflex");
		string stamp = SubtitlesStamp(id);
		try
		{
			Video.MoflexResult result = UsmVideo.Is(VideoBase(id)) ? SubtitleUsm(id, subtitles, text, p) : Video.EncodeMoflex(VideoPath(id), subtitles, text, p, background, StyleFor(GetSubtitles(id)).StereoDepth);
			SetRaw(id, File.ReadAllBytes(text));
			MarkSubtitlesBurned(id, stamp);
			return result;
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	private string ImgPath(string aid)
	{
		return Path.Combine(Dir, "images", Regex.Replace(aid, "[^a-zA-Z0-9_.-]+", "_") + ".tex");
	}

	public bool ImageModified(string aid)
	{
		return File.Exists(ImgPath(aid));
	}

	public (byte[] Rgba, int W, int H) ImageRgba(string aid, bool original = false)
	{
		byte[] d = ((!original && ImageModified(aid)) ? File.ReadAllBytes(ImgPath(aid)) : ReadAsset(aid));
		ITexture texture = Textures.Open(Oriented(d)) ?? throw new InvalidDataException(Tr.T("Formato de imagen no reconocido"));
		return (Rgba: texture.ToRgba(), W: texture.Width, H: texture.Height);
	}

	private byte[] Oriented(byte[] d)
	{
		ProjectIndex? index = Index;
		if (index == null || !index.CtpkTopDown || !CtpkTexture.Is(d) || d[13] != 0)
		{
			return d;
		}
		byte[] array = (byte[])d.Clone();
		array[13] = 1;
		return array;
	}

	public void ImportImage(string aid, byte[] rgba, int w, int h)
	{
		byte[] bytes = (Textures.Open(Oriented(ReadAsset(aid))) ?? throw new InvalidDataException(Tr.T("Formato de imagen no reconocido"))).Rebuild(rgba, w, h);
		Directory.CreateDirectory(Path.Combine(Dir, "images"));
		File.WriteAllBytes(ImgPath(aid), bytes);
		Touch();
	}

	public void RevertImage(string aid)
	{
		string path = ImgPath(aid);
		if (File.Exists(path))
		{
			File.Delete(path);
			Touch();
		}
	}

	public List<string> ModifiedImages()
	{
		return (from e in Index.Images
			where ImageModified(e.Id)
			select e.Id).ToList();
	}

	private string AudioPath(string aid)
	{
		return Path.Combine(Dir, "audio", Regex.Replace(aid, "[^a-zA-Z0-9_.-]+", "_") + ".mca");
	}

	public bool AudioModified(string aid)
	{
		return File.Exists(AudioPath(aid));
	}

	public List<string> ModifiedAudio()
	{
		string path = Path.Combine(Dir, "audio");
		if (!Directory.Exists(path))
		{
			return new List<string>();
		}
		HashSet<string> files = Directory.GetFiles(path).Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
		return (from e in Index.Audio
			where files.Contains(Path.GetFileName(AudioPath(e.Id)))
			select e.Id).ToList();
	}

	public IAudioClip GetClip(string aid, bool original = false)
	{
		return AudioClips.Open((!original && AudioModified(aid)) ? File.ReadAllBytes(AudioPath(aid)) : ReadAsset(aid));
	}

	public Mca GetMca(string aid, bool original = false)
	{
		return (Mca)GetClip(aid, original);
	}

	public byte[] AudioWav(string aid, bool original = false)
	{
		IAudioClip clip = GetClip(aid, original);
		return Wav.Write(clip.Decode(), clip.Rate);
	}

	public (double Seconds, bool Resampled) ImportAudio(string aid, byte[] wav)
	{
		IAudioClip audioClip = AudioClips.Open(ReadAsset(aid));
		(float[][] Channels, int Rate) tuple = Wav.Read(wav);
		float[][] item = tuple.Channels;
		int item2 = tuple.Rate;
		short[][] array = Wav.Convert(item, item2, audioClip.Channels, audioClip.Rate);
		if (array[0].Length == 0)
		{
			throw new InvalidDataException(Tr.T("El WAV está vacío."));
		}
		byte[] bytes = audioClip.Rebuild(array);
		Directory.CreateDirectory(Path.Combine(Dir, "audio"));
		File.WriteAllBytes(AudioPath(aid), bytes);
		Touch();
		return (Seconds: (double)array[0].Length / (double)audioClip.Rate, Resampled: item2 != audioClip.Rate || item.Length != audioClip.Channels);
	}

	public void RevertAudio(string aid)
	{
		string path = AudioPath(aid);
		if (File.Exists(path))
		{
			File.Delete(path);
			Touch();
		}
	}

	public string VideoPath(string id)
	{
		return id.Contains('|') ? ContainedVideo(id) : Abs(id);
	}

	public Stats GetStats()
	{
		int num;
		int num2;
		lock (gate)
		{
			num = Texts.Values.Sum((Dictionary<string, string> v) => v.Count);
			num2 = Drafts.Values.Sum((HashSet<string> d) => d.Count);
		}
		return new Stats(Index.Texts.Sum((TextEntry e) => e.Pages), num - num2, Index.Images.Count, ModifiedImages().Count, Index.Audio.Count, ModifiedAudio().Count, Index.Video.Count, num2);
	}

	private bool StillText(string aid)
	{
		try
		{
			GetGmd(aid);
			return true;
		}
		catch (Exception ex) when (ex is InvalidDataException || ex is KeyNotFoundException)
		{
			return false;
		}
	}

	public Dictionary<string, byte[]> ChangedFiles(Progress? p = null, double share = 1.0, bool credits = false)
	{
		SortedDictionary<string, Dictionary<string, (string Kind, string Aid)>> changes = new SortedDictionary<string, Dictionary<string, (string, string)>>(StringComparer.Ordinal);
		List<string> list;
		lock (gate)
		{
			list = Texts.Keys.ToList();
		}
		foreach (string item in ModifiedRaw())
		{
			Add(item, "raw");
		}
		HashSet<string> listed = Index.Texts.Select((TextEntry t) => t.Id).ToHashSet();
		List<string> stale = list.Where((string aid) => !listed.Contains(aid) && !StillText(aid)).ToList();
		foreach (string item2 in list.Except(stale))
		{
			AddAt(TextTarget(item2), "gmd", item2);
		}
		if (credits)
		{
			foreach (string item3 in CreditTextIds())
			{
				Add(item3, "gmd");
			}
		}
		foreach (string item4 in ModifiedImages())
		{
			Add(item4, "tex");
		}
		foreach (string item5 in ModifiedAudio())
		{
			Add(item5, "mca");
		}
		lock (gate)
		{
			Skipped.Clear();
			Skipped.AddRange(stale);
		}
		Dictionary<string, byte[]> companions = new Dictionary<string, byte[]>();
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>();
		int num = 0;
		string key;
		foreach (KeyValuePair<string, Dictionary<string, (string, string)>> item6 in changes)
		{
			item6.Deconstruct(out key, out var value);
			string rel = key;
			Dictionary<string, (string, string)> items = value;
			p?.Invoke(share * (double)num++ / (double)Math.Max(1, changes.Count), Tr.T("Generando ") + rel);
			dictionary[rel] = Compose(rel, () => ReadFile(rel), items);
		}
		foreach (KeyValuePair<string, byte[]> item7 in companions)
		{
			item7.Deconstruct(out key, out var value2);
			string key2 = key;
			byte[] value3 = value2;
			dictionary.TryAdd(key2, value3);
		}
		return dictionary;
		void Add(string aid, string kind)
		{
			AddAt(aid, kind, aid);
		}
		void AddAt(string place, string kind, string aid)
		{
			int num2 = place.IndexOf('|');
			string key3 = ((num2 < 0) ? place : place.Substring(0, num2));
			string text;
			if (num2 >= 0)
			{
				int num3 = num2 + 1;
				text = place.Substring(num3, place.Length - num3);
			}
			else
			{
				text = "";
			}
			string key4 = text;
			if (!changes.TryGetValue(key3, out Dictionary<string, (string, string)> value4))
			{
				value4 = (changes[key3] = new Dictionary<string, (string, string)>());
			}
			value4[key4] = (kind, aid);
		}
		byte[] Compose(string id, Func<byte[]> original, Dictionary<string, (string Kind, string Aid)> dictionary2)
		{
			bool flag = dictionary2.TryGetValue("", out (string, string) value4);
			if (!flag || dictionary2.Count != 1)
			{
				if (!flag && IsCpk(id))
				{
					Cpk cpk = new Cpk(Abs(id));
					try
					{
						foreach (IGrouping<string, KeyValuePair<string, (string, string)>> g in from x in dictionary2
							group x by x.Key.Split('|')[0])
						{
							Dictionary<string, (string, string)> items2 = g.ToDictionary((KeyValuePair<string, (string Kind, string Aid)> x) =>
							{
								if (x.Key.Length <= g.Key.Length)
								{
									return "";
								}
								string key3 = x.Key;
								int num2 = g.Key.Length + 1;
								return key3.Substring(num2, key3.Length - num2);
							}, (KeyValuePair<string, (string Kind, string Aid)> x) => x.Value);
							cpk.Set(g.Key, Compose(id + "|" + g.Key, () => cpk.Get(g.Key), items2));
						}
						string text = Path.Combine(Dir, "export_tmp");
						Directory.CreateDirectory(text);
						string text2 = Path.Combine(text, Path.GetFileName(id));
						cpk.BuildTo(text2);
						return Rebuild.FileRef(text2);
					}
					finally
					{
						if (cpk != null)
						{
							((IDisposable)cpk).Dispose();
						}
					}
				}
				Container c = OpenContainer(id, flag ? DataFor(value4) : original());
				HashSet<string> hashSet = c.Paths.ToHashSet();
				foreach (IGrouping<string, KeyValuePair<string, (string, string)>> g2 in from x in dictionary2
					where x.Key.Length > 0
					group x by x.Key.Split('|')[0])
				{
					if (hashSet.Contains(g2.Key))
					{
						Dictionary<string, (string, string)> items3 = g2.ToDictionary((KeyValuePair<string, (string Kind, string Aid)> x) =>
						{
							if (x.Key.Length <= g2.Key.Length)
							{
								return "";
							}
							string key3 = x.Key;
							int num2 = g2.Key.Length + 1;
							return key3.Substring(num2, key3.Length - num2);
						}, (KeyValuePair<string, (string Kind, string Aid)> x) => x.Value);
						c.Set(g2.Key, Compose(id + "|" + g2.Key, () => c.Get(g2.Key), items3));
					}
				}
				byte[] result = c.Build();
				if (c is CapcomPackContainer capcomPackContainer)
				{
					companions[capcomPackContainer.IndexPath] = capcomPackContainer.Index;
				}
				if (c is PairedContainer pairedContainer)
				{
					companions[pairedContainer.IndexPath] = pairedContainer.Index;
				}
				return result;
			}
			return DataFor(value4);
		}
		byte[] DataFor((string Kind, string Aid) x)
		{
			return x.Kind switch
			{
				"gmd" => BuiltGmd(x.Aid, credits), 
				"mca" => File.ReadAllBytes(AudioPath(x.Aid)), 
				"raw" => RawData(x.Aid), 
				_ => File.ReadAllBytes(ImgPath(x.Aid)), 
			};
		}
	}

	// LayeredFS: a folder with only the changed files, which a 3DS can use on top of the game.
	public (string Folder, int Files) ExportLayeredFs(string titleId, Progress? p, string? into = null)
	{
		string text = into ?? Path.Combine(Folders.Exports, Folders.SafeFileName(Name) + " - parche LayeredFS");
		if (Directory.Exists(text))
		{
			Directory.Delete(text, recursive: true);
		}
		InlineArray5<string> buffer = default;
		buffer[0] = text;
		buffer[1] = "luma";
		buffer[2] = "titles";
		buffer[3] = titleId;
		buffer[4] = "romfs";
		string text2 = Path.Combine(buffer);
		Dictionary<string, byte[]> dictionary = ExportFiles(p, 1.0);
		foreach (var (text4, array2) in dictionary)
		{
			string text5 = ((text4 == "@exefs/code") ? Path.Combine(Path.GetDirectoryName(text2), "code.bin") : Path.Combine(text2, text4.Replace('/', Path.DirectorySeparatorChar)));
			Directory.CreateDirectory(Path.GetDirectoryName(text5));
			string text6 = Rebuild.RefPath(array2);
			if (text6 != null)
			{
				File.Copy(text6, text5, overwrite: true);
			}
			else
			{
				File.WriteAllBytes(text5, array2);
			}
		}
		WriteLocale(text, titleId);
		p?.Invoke(1.0, "Listo");
		return (Folder: text, Files: dictionary.Count);
	}

	public string? CiaSource()
	{
		string text = ((string?)Meta["cia_source"]) ?? ((string?)Meta["source"]) ?? "";
		if (!text.EndsWith(".cia", StringComparison.OrdinalIgnoreCase) || !File.Exists(text))
		{
			return null;
		}
		return text;
	}

	public (string Path, int Files, long Size) SaveCia(string outPath, string sourceCia, Progress? p)
	{
		if (string.Equals(Path.GetFullPath(outPath), Path.GetFullPath(sourceCia), StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException(Tr.T("Elige otro nombre: no se puede sobrescribir el .cia original."));
		}
		var (fileStream, _, text) = Ctr.OpenNcch(sourceCia);
		fileStream.Dispose();
		string text2 = text;
		if (text2 != TitleId)
		{
			if ((bool?)Meta["title_id_guess"] != true)
			{
				throw new InvalidOperationException(Tr.F("Ese .cia es de otro juego o región ({0}); el proyecto es de {1}.", text2, TitleId));
			}
			Meta["title_id"] = text2;
			Meta["title_id_guess"] = false;
		}
		Dictionary<string, byte[]> dictionary = ExportFiles(p, 0.1);
		byte[] array = Ctr.ReadExefsFile(sourceCia, "icon");
		byte[] smdh = null;
		if (array != null)
		{
			Smdh smdh2 = new Smdh(array);
			ApplyHomeTitles(smdh2);
			ApplyRegion(smdh2);
			smdh = smdh2.Data;
		}
		byte[] marker = Brand.Marker(Brand.Fingerprint(Uid, TranslatedBy), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
		Rebuild.BuildCia(sourceCia, RomFs, dictionary, outPath, (double x, string d) =>
		{
			p?.Invoke(0.1 + 0.9 * x, d);
		}, smdh, marker);
		Meta["cia_source"] = Path.GetFullPath(sourceCia);
		SaveMeta();
		GameSmdh();
		return (Path: Path.GetFullPath(outPath), Files: dictionary.Count, Size: new FileInfo(outPath).Length);
	}

	public string? GameSource()
	{
		string[] array = new string[3]
		{
			(string?)Meta["cia_source"],
			(string?)Meta["image_source"],
			(string?)Meta["source"]
		};
		foreach (string text in array)
		{
			if (!string.IsNullOrEmpty(text) && File.Exists(text) && IsGameFile(text))
			{
				return text;
			}
		}
		return null;
	}

	public static bool IsGameFile(string path)
	{
		switch (Path.GetExtension(path).ToLowerInvariant())
		{
		case ".cia":
		case ".cci":
		case ".3ds":
		case ".cxi":
			return true;
		default:
			return false;
		}
	}

	public static bool IsCartImage(string path)
	{
		string text = Path.GetExtension(path).ToLowerInvariant();
		if (text == ".cci" || text == ".3ds")
		{
			return true;
		}
		return false;
	}

	public static bool CanMake(string source, string ext)
	{
		string text = Path.GetExtension(source).ToLowerInvariant();
		switch (ext.ToLowerInvariant())
		{
		case ".cia":
			return text == ".cia";
		case ".cci":
		case ".3ds":
		{
			bool result;
			switch (text)
			{
			case ".cia":
			case ".cci":
			case ".3ds":
				result = true;
				break;
			default:
				result = false;
				break;
			}
			return result;
		}
		default:
			return false;
		}
	}

	public (string Path, int Files, long Size) SaveGame(string outPath, string source, Progress? p)
	{
		string text = Path.GetExtension(outPath).ToLowerInvariant();
		if (!CanMake(source, text))
		{
			throw new InvalidOperationException((text == ".cia") ? (Tr.T("Para crear un .cia hace falta partir de un .cia (tu juego original es ") + Path.GetExtension(source) + Tr.T("). Elige .cci / .3ds o el parche LayeredFS.")) : Tr.F("No se puede crear un {0} a partir de un {1}.", text, Path.GetExtension(source)));
		}
		if (text == ".cia")
		{
			return SaveCia(outPath, source, p);
		}
		if (string.Equals(Path.GetFullPath(outPath), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException(Tr.T("Elige otro nombre: no se puede sobrescribir el juego original."));
		}
		var (fileStream, _, text2) = Ctr.OpenNcch(source);
		fileStream.Dispose();
		if (text2 != TitleId)
		{
			if ((bool?)Meta["title_id_guess"] != true)
			{
				throw new InvalidOperationException(Tr.F("Ese archivo es de otro juego o región ({0}); el proyecto es de {1}.", text2, TitleId));
			}
			Meta["title_id"] = text2;
			Meta["title_id_guess"] = false;
		}
		Dictionary<string, byte[]> dictionary = ExportFiles(p, 0.1);
		byte[] smdh = null;
		byte[] array = Ctr.ReadExefsFile(source, "icon");
		if (array != null)
		{
			Smdh smdh2 = new Smdh(array);
			ApplyHomeTitles(smdh2);
			ApplyRegion(smdh2);
			smdh = smdh2.Data;
		}
		byte[] marker = Brand.Marker(Brand.Fingerprint(Uid, TranslatedBy), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
		Action<double, string> progress = (double x, string d) =>
		{
			p?.Invoke(0.1 + 0.9 * x, d);
		};
		if (IsCartImage(source))
		{
			Rebuild.BuildCci(source, RomFs, dictionary, outPath, progress, smdh, marker);
		}
		else
		{
			Rebuild.CiaToCci(source, RomFs, dictionary, outPath, progress, smdh, marker);
		}
		Meta[IsCartImage(source) ? "image_source" : "cia_source"] = Path.GetFullPath(source);
		SaveMeta();
		GameSmdh();
		return (Path: Path.GetFullPath(outPath), Files: dictionary.Count, Size: new FileInfo(outPath).Length);
	}

	private Dictionary<string, byte[]> ExportFiles(Progress? p, double share)
	{
		Dictionary<string, byte[]> dictionary = ChangedFiles(p, share, credits: true);
		dictionary["creditos_traduccion.txt"] = CreditsFileData();
		return dictionary;
	}

	public void SaveFile(string path)
	{
		string text = path + ".tmp";
		ZipArchive z = ZipFile.Open(text, ZipArchiveMode.Create);
		try
		{
			JsonObject jsonObject = Meta.DeepClone().AsObject();
			jsonObject.Remove("dirty");
			jsonObject.Remove("save_path");
			Put("tsproj.json", Tr.T("{\"format\": \"turnabout-studio\", \"version\": 1}"));
			Put("project.json", jsonObject.ToJsonString(Json));
			lock (gate)
			{
				Put("texts.json", JsonSerializer.Serialize(Texts, Json));
			}
			string[] array = new string[4] { "drafts.json", "glossary.json", AnchorFile, IdFile };
			foreach (string name in array)
			{
				string text2 = MachineFile(name);
				if (text2 != null)
				{
					Put(name, text2);
				}
			}
			string path2 = Path.Combine(Dir, "images");
			if (Directory.Exists(path2))
			{
				array = Directory.GetFiles(path2, "*.tex");
				foreach (string text3 in array)
				{
					z.CreateEntryFromFile(text3, "images/" + Path.GetFileName(text3));
				}
			}
			string path3 = Path.Combine(Dir, "audio");
			if (Directory.Exists(path3))
			{
				array = Directory.GetFiles(path3, "*.mca");
				foreach (string text4 in array)
				{
					z.CreateEntryFromFile(text4, "audio/" + Path.GetFileName(text4));
				}
			}
			if (File.Exists(IconFile))
			{
				z.CreateEntryFromFile(IconFile, "icon.smdh");
			}
			if (Directory.Exists(SubsDir))
			{
				array = Directory.GetFiles(SubsDir, "*.json");
				foreach (string text5 in array)
				{
					z.CreateEntryFromFile(text5, "subs/" + Path.GetFileName(text5));
				}
				foreach (string baseUsm in Directory.GetFiles(SubsDir, "*.base.usm"))
				{
					z.CreateEntryFromFile(baseUsm, "subs/" + Path.GetFileName(baseUsm));
				}
			}
			Dictionary<string, string> dictionary = RawIndex();
			if (dictionary.Count > 0)
			{
				Put("raw.json", JsonSerializer.Serialize(dictionary, Json));
				foreach (string value in dictionary.Values)
				{
					z.CreateEntryFromFile(Path.Combine(RawDir, value), "raw/" + value);
				}
			}
			if (Directory.Exists(FontsDir))
			{
				array = Directory.GetFiles(FontsDir);
				foreach (string text6 in array)
				{
					z.CreateEntryFromFile(text6, "fonts/" + Path.GetFileName(text6));
				}
			}
		}
		finally
		{
			if (z != null)
			{
				((IDisposable)z).Dispose();
			}
		}
		File.Move(text, path, overwrite: true);
		Meta["save_path"] = Path.GetFullPath(path);
		Meta["dirty"] = false;
		SaveMeta();
		void Put(string entryName, string value)
		{
			using StreamWriter streamWriter = new StreamWriter(z.CreateEntry(entryName, CompressionLevel.Optimal).Open());
			streamWriter.Write(value);
		}
	}

	public static JsonObject ReadFileMeta(string path)
	{
		using (ZipArchive zipArchive = ZipFile.OpenRead(path))
		{
			ZipArchiveEntry entry = zipArchive.GetEntry("tsproj.json");
			if (entry == null || (string?)JsonNode.Parse(ReadEntry(entry))?["format"] != "turnabout-studio")
			{
				throw new InvalidDataException(Tr.T("Ese archivo no es un proyecto de ") + Brand.App + ".");
			}
			return JsonNode.Parse(ReadEntry(zipArchive.GetEntry("project.json"))).AsObject();
		}
		static string ReadEntry(ZipArchiveEntry e)
		{
			using StreamReader streamReader = new StreamReader(e.Open());
			return streamReader.ReadToEnd();
		}
	}

	public static JsonObject? NeedsSource(string path)
	{
		JsonObject jsonObject = ReadFileMeta(path);
		string uid = (string?)jsonObject["uid"];
		if (uid != null && List().Any((ProjectInfo p) => p.Uid == uid))
		{
			return null;
		}
		string path2 = ((string?)jsonObject["source"]) ?? "";
		string text = ((string?)jsonObject["romfs"]) ?? "";
		if (File.Exists(path2) || Directory.Exists(path2) || WaitingGame(jsonObject) != null)
		{
			return null;
		}
		if (Directory.Exists(text) && !text.StartsWith(ProjectsDir, StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return jsonObject;
	}

	private static string? WaitingGame(JsonObject meta)
	{
		string name = Path.GetFileName(((string?)meta["source"]) ?? "");
		string tid = ((string?)meta["title_id"]) ?? "";
		List<string> source = Folders.WaitingGames();
		string? text = source.FirstOrDefault((string g) => Path.GetFileName(g).Equals(name, StringComparison.OrdinalIgnoreCase));
		if (text == null)
		{
			if (tid.Length != 16)
			{
				return null;
			}
			text = source.FirstOrDefault((string g) => Path.GetFileName(g).Contains(tid, StringComparison.OrdinalIgnoreCase));
		}
		return text;
	}

	public static Project OpenFile(string path, string? source, Progress? p)
	{
		JsonObject jsonObject = ReadFileMeta(path);
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>();
		Dictionary<string, Dictionary<string, string>> data;
		using (ZipArchive zipArchive = ZipFile.OpenRead(path))
		{
			using (StreamReader streamReader = new StreamReader(zipArchive.GetEntry("texts.json").Open()))
			{
				data = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(streamReader.ReadToEnd(), Json) ?? new Dictionary<string, Dictionary<string, string>>();
			}
			foreach (ZipArchiveEntry item3 in zipArchive.Entries.Where((ZipArchiveEntry e) =>
			{
				bool flag2 = (e.FullName.StartsWith("images/") && e.FullName.EndsWith(".tex")) || (e.FullName.StartsWith("audio/") && e.FullName.EndsWith(".mca")) || (e.FullName.StartsWith("subs/") && (e.FullName.EndsWith(".json") || e.FullName.EndsWith(".base.usm"))) || e.FullName.StartsWith("raw/") || e.FullName.StartsWith("fonts/");
				if (!flag2)
				{
					bool flag3;
					switch (e.FullName)
					{
					case "raw.json":
					case "icon.smdh":
					case "drafts.json":
					case "glossary.json":
					case "anchors.json":
					case "ids.json":
						flag3 = true;
						break;
					default:
						flag3 = false;
						break;
					}
					flag2 = flag3;
				}
				return flag2;
			}))
			{
				using Stream stream = item3.Open();
				MemoryStream memoryStream = new MemoryStream();
				stream.CopyTo(memoryStream);
				dictionary[item3.FullName] = memoryStream.ToArray();
			}
		}
		string uid = (string?)jsonObject["uid"];
		ProjectInfo projectInfo = ((uid == null) ? null : List().FirstOrDefault((ProjectInfo x) => x.Uid == uid));
		string text;
		string text2;
		if (projectInfo != null)
		{
			text = projectInfo.Id;
			text2 = Path.Combine(ProjectsDir, text);
		}
		else
		{
			(text, text2) = NewDir(((string?)jsonObject["name"]) ?? "Proyecto");
			try
			{
				if (string.IsNullOrEmpty(source))
				{
					string text3 = ((string?)jsonObject["source"]) ?? "";
					source = ((File.Exists(text3) || Directory.Exists(text3)) ? text3 : (WaitingGame(jsonObject) ?? ((string?)jsonObject["romfs"])));
				}
				(string RomFs, string? TitleId) tuple2 = PrepareSource(text2, source, p);
				string item = tuple2.RomFs;
				string item2 = tuple2.TitleId;
				JsonObject jsonObject2 = jsonObject.DeepClone().AsObject();
				jsonObject2["romfs"] = item;
				jsonObject2["source"] = Path.GetFullPath(source);
				if (item2 != null)
				{
					jsonObject2["title_id"] = item2;
					jsonObject2["title_id_guess"] = false;
				}
				AtomicWrite(Path.Combine(text2, "project.json"), jsonObject2.ToJsonString(Json));
			}
			catch
			{
				TryDelete(text2);
				throw;
			}
		}
		SaveJson(Path.Combine(text2, "texts.json"), data);
		if (!dictionary.ContainsKey(AnchorFile))
		{
			File.Delete(Path.Combine(text2, AnchorFile));
		}
		if (!dictionary.ContainsKey(IdFile))
		{
			File.Delete(Path.Combine(text2, IdFile));
		}
		string[] array = new string[4] { "images", "audio", "raw", "fonts" };
		foreach (string path2 in array)
		{
			string path3 = Path.Combine(text2, path2);
			if (Directory.Exists(path3))
			{
				Directory.Delete(path3, recursive: true);
			}
			Directory.CreateDirectory(path3);
		}
		array = new string[3] { "raw.json", "drafts.json", "glossary.json" };
		foreach (string path4 in array)
		{
			if (File.Exists(Path.Combine(text2, path4)))
			{
				File.Delete(Path.Combine(text2, path4));
			}
		}
		if (Directory.Exists(Path.Combine(text2, "subs")))
		{
			array = Directory.GetFiles(Path.Combine(text2, "subs"), "*.json").Concat(Directory.GetFiles(Path.Combine(text2, "subs"), "*.base.usm")).ToArray();
			for (int num = 0; num < array.Length; num++)
			{
				File.Delete(array[num]);
			}
		}
		foreach (var (text5, bytes) in dictionary)
		{
			string text6 = text5.Split('/')[0];
			if (text6 == "subs")
			{
				Directory.CreateDirectory(Path.Combine(text2, "subs"));
			}
			bool flag;
			switch (text6)
			{
			case "images":
			case "audio":
			case "raw":
			case "subs":
			case "fonts":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			File.WriteAllBytes(flag ? Path.Combine(text2, text6, Path.GetFileName(text5)) : Path.Combine(text2, text5), bytes);
		}
		if (jsonObject["sd3_order"] == null)
		{
			// The pictures just copied come from an older Kiri: check them again.
			JsonObject kept = ReadMeta(text2);
			if (kept.Remove("sd3_order"))
			{
				AtomicWrite(Path.Combine(text2, "project.json"), kept.ToJsonString(Json));
			}
		}
		Project project = new Project(text);
		if (project.Index == null)
		{
			project.BuildIndex(p);
			project.SyncKeys();
		}
		project.Meta["save_path"] = Path.GetFullPath(path);
		project.Meta["dirty"] = false;
		project.SaveMeta();
		return project;
	}

	private void SaveExplore(ExploreReport r)
	{
		lock (gate)
		{
			SaveJson(ExplorePath, r);
		}
	}

	public ExploreReport? LoadExplore()
	{
		try
		{
			return Explorer.Upgrade(Load<ExploreReport>("explore.json"));
		}
		catch (JsonException)
		{
			return null;
		}
	}

	public ExploreReport Explore(Progress? p, SkipSignal? skip = null)
	{
		List<string> list = (from f in Directory.EnumerateFiles(RomFs, "*", SearchOption.AllDirectories)
			select Path.GetRelativePath(RomFs, f).Replace('\\', '/')).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		if (ExtractCode() != null)
		{
			list.Add("@exefs/code");
		}
		ExploreReport exploreReport = Explorer.Survey(list, ReadFile, texts: true, p, ExploreOpen, ExploreSize, skip);
		p?.Invoke(1.0, Tr.F("Guardando el informe ({0:N0} archivos)…", exploreReport.Items.Count));
		SaveExplore(exploreReport);
		return exploreReport;
	}

	public List<TextHit> FindText(string needle, Progress? p = null, int max = 300)
	{
		List<TextHit> hits = new List<TextHit>();
		needle = needle.Trim();
		if (needle.Length < 2)
		{
			return hits;
		}
		List<(string Name, byte[] Bytes)> needles = TextFinder.Encodings(needle);
		HashSet<string> texts = (Index?.Texts.Select((TextEntry t) => t.Id) ?? Enumerable.Empty<string>()).ToHashSet(StringComparer.Ordinal);
		Func<string, string, long, bool> inTexts = (string id, string via, long at) =>
		{
			if (!texts.Contains(id))
			{
				return false;
			}
			if (Index != null && Index.Detected.TryGetValue(id, out FoundTexts found) && via.Length == 0)
			{
				return found.Strings.Any((FoundString s) => at >= s.Offset && at < s.Offset + Math.Max(1, s.Bytes));
			}
			return true;
		};
		List<string> list = (from f in Directory.EnumerateFiles(RomFs, "*", SearchOption.AllDirectories)
			select Path.GetRelativePath(RomFs, f).Replace('\\', '/')).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		if (ExtractCode() != null)
		{
			list.Add("@exefs/code");
		}
		for (int i = 0; i < list.Count && hits.Count < max; i++)
		{
			string rel = list[i];
			p?.Invoke((double)i / (double)list.Count, rel);
			try
			{
				if (rel.EndsWith(".usm", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				Container container = ExploreOpen(rel);
				if (container != null)
				{
					using (container as IDisposable)
					{
						foreach (string path in container.Paths)
						{
							if (hits.Count >= max)
							{
								break;
							}
							byte[] entry = container.Get(path);
							if (entry.Length > 0)
							{
								TextFinder.Search(rel + "|" + path, "", entry, needles, hits, inTexts, 0, max);
							}
						}
					}
				}
				else if (ExploreSize(rel) <= 268435456)
				{
					TextFinder.Search(rel, "", ReadFile(rel), needles, hits, inTexts, 0, max);
				}
			}
			catch (Exception)
			{
			}
		}
		p?.Invoke(1.0, "");
		return hits;
	}

	private long ExploreSize(string rel)
	{
		if (!(rel == "@exefs/code"))
		{
			return new FileInfo(Abs(rel)).Length;
		}
		return 1048576L;
	}

	private Container? ExploreOpen(string rel)
	{
		if (!IsCpk(rel))
		{
			string text = Paired.IndexFor(rel);
			if (text == null || !File.Exists(Abs(text)))
			{
				if (!(rel != "@exefs/code") || ExploreSize(rel) <= 33554432 || !Xfsa.Is(Peek(rel, 36)))
				{
					return null;
				}
				return new XfsaFileContainer(Abs(rel));
			}
			return new PairedContainer(Paired.Open(rel, ReadFile(text), ReadFile(rel)), text);
		}
		return new CpkContainer(new Cpk(Abs(rel)));
	}

	public bool IsDetected(string aid)
	{
		return Index?.Detected.ContainsKey(aid) ?? false;
	}

	private static FoundTexts MergeDetected(ProjectIndex? old, string aid, FoundTexts fresh)
	{
		if (old == null || !old.Detected.TryGetValue(aid, out FoundTexts value))
		{
			return fresh;
		}
		if (value.Size != fresh.Size)
		{
			return value;
		}
		Dictionary<int, FoundString> byOffset = fresh.Strings.GroupBy((FoundString s) => s.Offset).ToDictionary((IGrouping<int, FoundString> g) => g.Key, (IGrouping<int, FoundString> g) => g.First());
		FoundTexts merged = new FoundTexts
		{
			Size = fresh.Size,
			Base = value.Base,
			SelfRelative = value.SelfRelative,
			// Remember that this file must not grow. If it did, the game would not start.
			Fixed = value.Fixed || fresh.Fixed
		};
		HashSet<int> seen = new HashSet<int>();
		foreach (FoundString o in value.Strings)
		{
			if (byOffset.TryGetValue(o.Offset, out FoundString n) && n.Bytes == o.Bytes && n.Enc == o.Enc)
			{
				o.Room = n.Room;
			}
			FoundString keep = o;
			merged.Strings.Add(keep);
			seen.Add(keep.Offset);
			seen.Add(o.Offset);
		}
		if (!value.HasPointers && fresh.HasPointers)
		{
			merged.Base = fresh.Base;
			merged.SelfRelative = fresh.SelfRelative;
			foreach (FoundString m in merged.Strings)
			{
				if (byOffset.TryGetValue(m.Offset, out FoundString n2) && n2.Bytes == m.Bytes && n2.Enc == m.Enc)
				{
					m.Pointers = n2.Pointers;
					m.Group = n2.Group;
				}
			}
		}
		merged.Strings.AddRange(fresh.Strings.Where((FoundString f) => !seen.Contains(f.Offset) && !merged.Strings.Any((FoundString m) => f.Offset < m.Offset + m.Bytes && m.Offset < f.Offset + f.Bytes)).OrderBy((FoundString f) => f.Offset).ToList());
		return merged;
	}

	private static string DetectedName(string aid)
	{
		string[] array = (from s in aid.Split('|')
			where !s.StartsWith('@')
			select s).ToArray();
		if (aid == "@exefs/code")
		{
			return Tr.T("Ejecutable del juego (code.bin)");
		}
		if (array.Length == 0)
		{
			return aid;
		}
		string[] array2 = array[^1].Split('/');
		if (array.Length <= 1)
		{
			return string.Join('/', array2.TakeLast(2));
		}
		return array[^2].Split('/')[^1] + " › " + array2[^1];
	}

	private Container OpenContainer(string id, byte[] data)
	{
		if (MoflexContainer.Is(data) && id.EndsWith(".moflex", StringComparison.OrdinalIgnoreCase))
		{
			return new MoflexContainer(data);
		}
		if (KonamiRes.TryOpen(data) is KonamiRes res)
		{
			return res;
		}
		Container container = Container.OpenNamed(id, data);
		if (container != null)
		{
			return container;
		}
		if (!id.Contains('|'))
		{
			string text = Paired.IndexFor(id);
			if (text != null && File.Exists(Abs(text)))
			{
				return new PairedContainer(Paired.Open(id, ReadFile(text), data), text);
			}
		}
		if (!id.Contains('|'))
		{
			string text2 = CapcomPack.IndexFor(id);
			if (text2 != null && File.Exists(Abs(text2)))
			{
				byte[] array = ReadFile(text2);
				if (CapcomPack.Is(data, array))
				{
					return new CapcomPackContainer(new CapcomPack(data, array), text2);
				}
			}
		}
		return (Container)(((object)Packed.TryOpen(data)) ?? ((object)(Embedded.TryOpen(data) ?? throw new InvalidDataException(Tr.T("No es un archivo contenedor: ") + id))));
	}

	private IMessages OpenMessages(string aid, byte[] data)
	{
		ProjectIndex? index = Index;
		if (index == null || !index.Detected.TryGetValue(aid, out FoundTexts value))
		{
			return Messages.Open(data);
		}
		return new DetectedText(data, value);
	}

	public (int Bytes, int Max, bool Grows)? TextRoom(string aid, string key, string? text)
	{
		if (!IsDetected(aid))
		{
			return null;
		}
		DetectedText detectedText = (DetectedText)GetGmd(aid);
		string[] array = key.Split(':');
		int num = int.Parse(array[0]);
		int index = int.Parse(array[1]);
		string text2 = detectedText.Sections[num];
		(int, int) tuple = Gmd.Pages(text2).ElementAt(index);
		string text3 = (text ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
		string text4 = text2.Substring(0, tuple.Item1);
		string text5 = text2;
		int item = tuple.Item2;
		string section = text4 + text3 + text5.Substring(item, text5.Length - item);
		FoundString foundString = detectedText.String(num);
		int num2;
		try
		{
			num2 = detectedText.ByteCount(num, section);
		}
		catch (EncoderFallbackException)
		{
			num2 = int.MaxValue;
		}
		int item2 = num2;
		int bytes = foundString.Capacity;
		if (foundString.Group > 0 && !detectedText.CanGrow(num))
		{
			(int budget, List<int> members) = detectedText.Block(foundString.Group);
			List<string> wanted = WantedSections(detectedText, aid);
			int others = members.Where((int i) => i != num).Sum((int i) =>
			{
				int b = detectedText.BytesFor(i, wanted[i]);
				return ((b == int.MaxValue) ? detectedText.String(i).Bytes : b) + TextScan.Unit(detectedText.String(i).Enc);
			});
			bytes = Math.Max(bytes, budget - others - TextScan.Unit(foundString.Enc));
		}
		return (item2, bytes, detectedText.CanGrow(num));
	}

	private List<string> WantedSections(IMessages messages, string aid)
	{
		Dictionary<string, string> dictionary;
		lock (gate)
		{
			dictionary = (Texts.TryGetValue(aid, out Dictionary<string, string> value) ? new Dictionary<string, string>(value) : null);
		}
		List<string> list = new List<string>(messages.Sections);
		for (int num = 0; dictionary != null && num < list.Count; num++)
		{
			string text = list[num];
			List<(int, int)> pages = Gmd.Pages(text).ToList();
			for (int p = pages.Count - 1; p >= 0; p--)
			{
				if (dictionary.TryGetValue($"{num}:{p}", out var value2))
				{
					text = text.Substring(0, pages[p].Item1) + value2 + text.Substring(pages[p].Item2);
				}
			}
			list[num] = text;
		}
		return list;
	}

	private int? SavedBytes(string aid, string key)
	{
		string saved;
		lock (gate)
		{
			if (!Texts.TryGetValue(aid, out Dictionary<string, string> value) || !value.TryGetValue(key, out saved))
			{
				return null;
			}
		}
		return TextRoom(aid, key, saved)?.Bytes;
	}

	public (int Block, int Texts, int Budget, int Used)? BlockOf(string aid, string key)
	{
		if (!IsDetected(aid))
		{
			return null;
		}
		DetectedText g = (DetectedText)GetGmd(aid);
		int num = int.Parse(key.Split(':')[0]);
		int group = g.String(num).Group;
		if (group == 0 || g.CanGrow(num))
		{
			return null;
		}
		(int budget, List<int> members) = g.Block(group);
		List<string> wanted = WantedSections(g, aid);
		int used = members.Sum((int i) =>
		{
			int b = g.BytesFor(i, wanted[i]);
			return ((b == int.MaxValue) ? g.String(i).Bytes : b) + TextScan.Unit(g.String(i).Enc);
		});
		return (group, members.Count, budget, used);
	}

	public List<UnfittingText> UnfittingTexts(string? aid = null)
	{
		List<UnfittingText> result = new List<UnfittingText>();
		if (Index == null)
		{
			return result;
		}
		List<string> files;
		lock (gate)
		{
			files = Texts.Keys.Where((string k) => (aid == null || k == aid) && IsDetected(k)).ToList();
		}
		foreach (string file in files)
		{
			try
			{
				DetectedText g = (DetectedText)GetGmd(file);
				List<string> wanted = WantedSections(g, file);
				foreach (int i in g.Unfitting(wanted))
				{
					FoundString s = g.String(i);
					result.Add(new UnfittingText(file, DetectedName(file), $"{i}:0", s.Group, g.Sections[i], wanted[i], s.Bytes, g.BytesFor(i, wanted[i]), s.Capacity));
				}
			}
			catch (Exception)
			{
			}
		}
		return result;
	}

	public bool LeaveUnfitting { get; set; }

	public ExploreLogText ExploreLog(ExploreReport r, string appVersion, Progress? p = null)
	{
		List<IGrouping<(string, string, Explorer.Kind), ExploreItem>> list = (from i in r.Items
			group i by (Format: LogFormat(i), Status: i.Status, Kind: Explorer.KindOf(i)) into g
			orderby g.Key.Kind, g.Any(Explorer.Pending) descending, g.Count() descending
			select g).ToList();
		Dictionary<(string, string, Explorer.Kind), List<ExploreItem>> picks = new Dictionary<(string, string, Explorer.Kind), List<ExploreItem>>();
		foreach (IGrouping<(string, string, Explorer.Kind), ExploreItem> item2 in list)
		{
			picks[item2.Key] = (Open(item2.Key.Item2) ? Pick(item2.ToList(), 8) : item2.Take(1).ToList());
		}
		List<string> list2 = (from i in picks.Values.SelectMany((List<ExploreItem> x) => x)
			where i.Size > 0
			select i.Id).Distinct().OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		Dictionary<string, Sample> samples = new Dictionary<string, Sample>();
		Dictionary<string, Container> dictionary = new Dictionary<string, Container>();
		Dictionary<string, ExploreItem> dictionary2 = new Dictionary<string, ExploreItem>();
		foreach (ExploreItem item3 in r.Items)
		{
			dictionary2.TryAdd(item3.Id, item3);
		}
		try
		{
			for (int num = 0; num < list2.Count; num++)
			{
				if (num % 8 == 0)
				{
					p?.Invoke((double)num / (double)Math.Max(1, list2.Count) * 0.95, Tr.F("Leyendo ejemplos: {0} ({1:N0} / {2:N0})", Explorer.Pretty(list2[num]), num + 1, list2.Count));
				}
				samples[list2[num]] = Read(list2[num], dictionary2[list2[num]], dictionary);
			}
		}
		finally
		{
			foreach (Container value3 in dictionary.Values)
			{
				(value3 as IDisposable)?.Dispose();
			}
		}
		p?.Invoke(0.97, Tr.T("Escribiendo el informe…"));
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(32, 1, stringBuilder2);
		handler.AppendLiteral("# Informe del analizador · Kiri ");
		handler.AppendFormatted(appVersion);
		stringBuilder3.AppendLine(ref handler);
		stringBuilder.AppendLine();
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(9, 1, stringBuilder2);
		handler.AppendLiteral("- Juego: ");
		handler.AppendFormatted(Game);
		stringBuilder4.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(40, 3, stringBuilder2);
		handler.AppendLiteral("- ID: ");
		handler.AppendFormatted(TitleId);
		handler.AppendLiteral(" · código de producto: ");
		handler.AppendFormatted(Safe(() => ProductCode) ?? "?");
		handler.AppendLiteral(" · región: ");
		handler.AppendFormatted(Safe(() => ProductRegion) ?? "?");
		stringBuilder5.AppendLine(ref handler);
		stringBuilder.AppendLine(Tr.F("- Analizado el {0:yyyy-MM-dd HH:mm} · {1:N0} archivos revisados (también los de dentro de contenedores y comprimidos) · ", DateTimeOffset.FromUnixTimeMilliseconds((long)(r.Built * 1000.0)).ToLocalTime(), r.Items.Count) + ((r.Seconds > 0.0) ? Tr.F("el análisis tardó {0:N0} s", r.Seconds) : Tr.T("tiempo del análisis no medido (informe anterior)")));
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(93, 1, stringBuilder2);
		handler.AppendLiteral("- Informe generado el ");
		handler.AppendFormatted(DateTime.Now, Tr.T("yyyy-MM-dd HH:mm"));
		handler.AppendLiteral(". Las rutas son las de dentro del juego (« › » entra en un contenedor).");
		stringBuilder6.AppendLine(ref handler);
		stringBuilder.AppendLine();
		stringBuilder.AppendLine(Tr.T("## Totales por estado"));
		stringBuilder.AppendLine();
		stringBuilder.AppendLine(Tr.T("| Estado | Archivos | Tamaño |"));
		stringBuilder.AppendLine("|---|---:|---:|");
		string[] array = new string[9] { "editable", "container", "known", "understood", "unknown", "packed-unknown", "data", "model", "empty" };
		foreach (string st in array)
		{
			List<ExploreItem> list3 = r.Items.Where((ExploreItem i) => i.Status == st).ToList();
			if (list3.Count > 0)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder7 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(10, 3, stringBuilder2);
				handler.AppendLiteral("| ");
				handler.AppendFormatted(Explorer.Label(st));
				handler.AppendLiteral(" | ");
				handler.AppendFormatted(list3.Count, "N0");
				handler.AppendLiteral(" | ");
				handler.AppendFormatted(Mb(list3.Sum((ExploreItem i) => i.Size)));
				handler.AppendLiteral(" |");
				stringBuilder7.AppendLine(ref handler);
			}
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine(Tr.T("(Un contenedor cuenta su tamaño entero, también lo que tiene dentro.)"));
		Dictionary<Explorer.Kind, int> dictionary3 = r.Items.Where(Explorer.Pending).GroupBy(Explorer.KindOf).ToDictionary((IGrouping<Explorer.Kind, ExploreItem> g) => g.Key, (IGrouping<Explorer.Kind, ExploreItem> g) => g.Count());
		if (dictionary3.Count > 0)
		{
			stringBuilder.AppendLine(Tr.T("Archivos sin poder editarse todavía: ") + string.Join(", ", dictionary3.OrderBy((KeyValuePair<Explorer.Kind, int> x) => x.Key).Select((KeyValuePair<Explorer.Kind, int> x) =>
			{
				string text = $"{x.Value:N0} ";
				return text + x.Key switch
				{
					Explorer.Kind.Text => Tr.T("con texto"), 
					Explorer.Kind.Image => Tr.T("con imágenes"), 
					Explorer.Kind.Audio => Tr.T("de audio"), 
					_ => Tr.T("de vídeo"), 
				};
			})) + ".");
		}
		stringBuilder.AppendLine();
		StringBuilder stringBuilder8 = new StringBuilder(stringBuilder.ToString());
		stringBuilder2 = stringBuilder8;
		StringBuilder stringBuilder9 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(26, 1, stringBuilder2);
		handler.AppendLiteral("## Formatos encontrados (");
		handler.AppendFormatted(list.Count, "N0");
		handler.AppendLiteral(")");
		stringBuilder9.AppendLine(ref handler);
		stringBuilder8.AppendLine();
		stringBuilder8.Append(Table(list));
		stringBuilder8.AppendLine();
		bool flag = false;
		stringBuilder8.AppendLine(Tr.T("## Ejemplos de lo que no se puede editar"));
		stringBuilder8.AppendLine();
		stringBuilder8.AppendLine(Tr.T("Por formato: ruta dentro del juego, tamaño, primeros 32 bytes y los textos que se detectan en él."));
		stringBuilder8.AppendLine();
		List<IGrouping<(string, string, Explorer.Kind), ExploreItem>> list4 = list.Where((IGrouping<(string Format, string Status, Explorer.Kind Kind), ExploreItem> g) => Open(g.Key.Status)).ToList();
		for (int num3 = 0; num3 < list4.Count; num3++)
		{
			IGrouping<(string, string, Explorer.Kind), ExploreItem> grouping = list4[num3];
			if (stringBuilder8.Length > 1140000)
			{
				stringBuilder2 = stringBuilder8;
				StringBuilder stringBuilder10 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(60, 1, stringBuilder2);
				handler.AppendLiteral("… y ");
				handler.AppendFormatted(list4.Count - num3, "N0");
				handler.AppendLiteral(" formatos más sin ejemplos (el informe se ha recortado).");
				stringBuilder10.AppendLine(ref handler);
				flag = true;
				break;
			}
			stringBuilder2 = stringBuilder8;
			StringBuilder stringBuilder11 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(22, 4, stringBuilder2);
			handler.AppendLiteral("### ");
			handler.AppendFormatted(grouping.Key.Item1);
			handler.AppendLiteral(" · ");
			handler.AppendFormatted(Explorer.Label(grouping.Key.Item2));
			handler.AppendLiteral(" · ");
			handler.AppendFormatted(grouping.Count(), "N0");
			handler.AppendLiteral(" archivos · ");
			handler.AppendFormatted(Mb(grouping.Sum((ExploreItem i) => i.Size)));
			stringBuilder11.AppendLine(ref handler);
			foreach (ExploreItem item4 in picks[grouping.Key])
			{
				stringBuilder8.Append("- " + Explorer.Pretty(item4.Id) + " · " + Mb(item4.Size) + ((item4.Packing != null) ? (Tr.T(" · comprimido (") + item4.Packing + ")") : "") + ((item4.Note != null && item4.Texts == 0) ? (" · " + item4.Note) : ""));
				if (samples.TryGetValue(item4.Id, out Sample value))
				{
					if (value.Error != null)
					{
						stringBuilder2 = stringBuilder8;
						StringBuilder stringBuilder12 = stringBuilder2;
						handler = new StringBuilder.AppendInterpolatedStringHandler(25, 1, stringBuilder2);
						handler.AppendLiteral(" · no se ha podido leer: ");
						handler.AppendFormatted(value.Error);
						stringBuilder12.Append(ref handler);
					}
					else
					{
						stringBuilder2 = stringBuilder8;
						StringBuilder stringBuilder13 = stringBuilder2;
						handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder2);
						handler.AppendLiteral("\n  bytes: ");
						handler.AppendFormatted(Hex(value.Head, 32));
						stringBuilder13.Append(ref handler);
						if (value.Texts > 0)
						{
							stringBuilder8.Append(Tr.F("\n  {0:N0} textos detectados, p. ej.: ", value.Texts) + string.Join(" · ", value.Phrases.Select((string x) => "«" + x + "»")));
						}
					}
				}
				stringBuilder8.AppendLine();
			}
			stringBuilder8.AppendLine();
		}
		List<IGrouping<string, ExploreItem>> list5 = (from g in r.Items.Where((ExploreItem i) => Explorer.Pending(i) && Explorer.KindOf(i) == Explorer.Kind.Text).GroupBy(LogFormat)
			orderby g.Count() descending
			select g).ToList();
		stringBuilder2 = stringBuilder8;
		StringBuilder stringBuilder14 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(52, 1, stringBuilder2);
		handler.AppendLiteral("## Archivos con texto que aún no se pueden editar (");
		handler.AppendFormatted(list5.Sum((IGrouping<string, ExploreItem> g) => g.Count()), "N0");
		handler.AppendLiteral(")");
		stringBuilder14.AppendLine(ref handler);
		stringBuilder8.AppendLine();
		foreach (IGrouping<string, ExploreItem> item5 in list5)
		{
			stringBuilder2 = stringBuilder8;
			StringBuilder stringBuilder15 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(25, 3, stringBuilder2);
			handler.AppendLiteral("### ");
			handler.AppendFormatted(item5.Key);
			handler.AppendLiteral(" (");
			handler.AppendFormatted(item5.Count(), "N0");
			handler.AppendLiteral(" archivos, ");
			handler.AppendFormatted(item5.Sum((ExploreItem i) => i.Texts), "N0");
			handler.AppendLiteral(" textos)");
			stringBuilder15.AppendLine(ref handler);
			List<ExploreItem> list6 = item5.OrderByDescending((ExploreItem i) => i.Texts).ThenBy((ExploreItem i) => i.Id, StringComparer.Ordinal).ToList();
			for (int num4 = 0; num4 < list6.Count; num4++)
			{
				if (stringBuilder8.Length > 1615000)
				{
					stringBuilder2 = stringBuilder8;
					StringBuilder stringBuilder16 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(39, 1, stringBuilder2);
					handler.AppendLiteral("- … y ");
					handler.AppendFormatted(list6.Count - num4, "N0");
					handler.AppendLiteral(" más (el informe se ha recortado)");
					stringBuilder16.AppendLine(ref handler);
					flag = true;
					break;
				}
				stringBuilder2 = stringBuilder8;
				StringBuilder stringBuilder17 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(15, 3, stringBuilder2);
				handler.AppendLiteral("- ");
				handler.AppendFormatted(Explorer.Pretty(list6[num4].Id));
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(Mb(list6[num4].Size));
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(list6[num4].Texts, "N0");
				handler.AppendLiteral(" textos");
				stringBuilder17.AppendLine(ref handler);
			}
			stringBuilder8.AppendLine();
		}
		stringBuilder8.AppendLine(Tr.T("## Volcados para ingeniería inversa"));
		stringBuilder8.AppendLine();
		stringBuilder2 = stringBuilder8;
		StringBuilder stringBuilder18 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(85, 1, stringBuilder2);
		handler.AppendLiteral("Los ");
		handler.AppendFormatted(12);
		handler.AppendLiteral(" formatos desconocidos más frecuentes: primeros 64 bytes de ejemplares distintos.");
		stringBuilder18.AppendLine(ref handler);
		stringBuilder8.AppendLine();
		foreach (IGrouping<(string, string, Explorer.Kind), ExploreItem> item6 in list.Where((IGrouping<(string Format, string Status, Explorer.Kind Kind), ExploreItem> g) =>
		{
			string item = g.Key.Status;
			return (item == "unknown" || item == "packed-unknown") ? true : false;
		}).OrderByDescending((IGrouping<(string Format, string Status, Explorer.Kind Kind), ExploreItem> g) => g.Count()).Take(12))
		{
			List<ExploreItem> list7 = picks[item6.Key].Where((ExploreItem i) => samples.TryGetValue(i.Id, out Sample value2) && value2.Error == null && value2.Head.Length != 0).DistinctBy((ExploreItem i) => Hex(samples[i.Id].Head, 16)).Take(3)
				.ToList();
			if (list7.Count == 0)
			{
				continue;
			}
			stringBuilder2 = stringBuilder8;
			StringBuilder stringBuilder19 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(16, 2, stringBuilder2);
			handler.AppendLiteral("### ");
			handler.AppendFormatted(item6.Key.Item1);
			handler.AppendLiteral(" (");
			handler.AppendFormatted(item6.Count(), "N0");
			handler.AppendLiteral(" archivos)");
			stringBuilder19.AppendLine(ref handler);
			foreach (ExploreItem item7 in list7)
			{
				stringBuilder2 = stringBuilder8;
				StringBuilder stringBuilder20 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(3, 2, stringBuilder2);
				handler.AppendFormatted(Explorer.Pretty(item7.Id));
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(Mb(item7.Size));
				stringBuilder20.AppendLine(ref handler);
				stringBuilder8.AppendLine("```");
				stringBuilder8.Append(Dump(samples[item7.Id].Head));
				stringBuilder8.AppendLine("```");
			}
			stringBuilder8.AppendLine();
		}
		if (flag)
		{
			stringBuilder8.AppendLine(Tr.T("(Informe recortado para que no pase de unos 2 MB.)"));
		}
		StringBuilder stringBuilder21 = new StringBuilder(stringBuilder.ToString());
		stringBuilder2 = stringBuilder21;
		StringBuilder stringBuilder22 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(30, 2, stringBuilder2);
		handler.AppendLiteral("## Formatos principales (");
		handler.AppendFormatted(Math.Min(30, list.Count));
		handler.AppendLiteral(" de ");
		handler.AppendFormatted(list.Count, "N0");
		handler.AppendLiteral(")");
		stringBuilder22.AppendLine(ref handler);
		stringBuilder21.AppendLine();
		stringBuilder21.Append(Table(list.Take(30)));
		stringBuilder21.AppendLine();
		stringBuilder21.AppendLine(Tr.T("(Versión corta: el informe completo, con ejemplos y volcados, se guarda con «Guardar .log».)"));
		p?.Invoke(1.0, Tr.T("Informe listo"));
		return new ExploreLogText(Scrub(stringBuilder8.ToString()), Scrub(stringBuilder21.ToString()), flag);
		static bool Open(string text)
		{
			switch (text)
			{
			case "known":
			case "understood":
			case "unknown":
			case "packed-unknown":
				return true;
			default:
				return false;
			}
		}
		string Table(IEnumerable<IGrouping<(string Format, string Status, Explorer.Kind Kind), ExploreItem>> gs)
		{
			StringBuilder stringBuilder23 = new StringBuilder();
			stringBuilder23.AppendLine(Tr.T("| Nº | Tipo | Formato | Firma | Compresión | Tamaño | Estado | Apartado |"));
			stringBuilder23.AppendLine("|---:|---|---|---|---|---:|---|---|");
			foreach (IGrouping<(string, string, Explorer.Kind), ExploreItem> g in gs)
			{
				ExploreItem exploreItem = picks[g.Key].FirstOrDefault((ExploreItem i) => samples.ContainsKey(i.Id));
				string s = ((exploreItem != null && samples[exploreItem.Id].Head.Length != 0) ? Magic(samples[exploreItem.Id].Head) : "—");
				List<string> list8 = (from i in g
					where i.Packing != null
					select i.Packing).Distinct().ToList();
				string value2 = g.Select(Explorer.Section).FirstOrDefault((string text) => text != null) ?? ((g.Key.Item2 == "container") ? Tr.T("(se abre)") : "ninguno");
				StringBuilder stringBuilder24 = stringBuilder23;
				StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(25, 8, stringBuilder24);
				handler2.AppendLiteral("| ");
				handler2.AppendFormatted(g.Count(), "N0");
				handler2.AppendLiteral(" | ");
				handler2.AppendFormatted(KindName(g.Key.Item3));
				handler2.AppendLiteral(" | ");
				handler2.AppendFormatted(Cell(g.Key.Item1));
				handler2.AppendLiteral(" | ");
				handler2.AppendFormatted(Cell(s));
				handler2.AppendLiteral(" | ");
				handler2.AppendFormatted((list8.Count > 0) ? string.Join(", ", list8) : "—");
				handler2.AppendLiteral(" | ");
				handler2.AppendFormatted(Mb(g.Sum((ExploreItem i) => i.Size)));
				handler2.AppendLiteral(" | ");
				handler2.AppendFormatted(Explorer.Label(g.Key.Item2));
				handler2.AppendLiteral(" | ");
				handler2.AppendFormatted(value2);
				handler2.AppendLiteral(" |");
				stringBuilder24.AppendLine(ref handler2);
			}
			return stringBuilder23.ToString();
		}
	}

	private static List<ExploreItem> Pick(List<ExploreItem> items, int n)
	{
		List<ExploreItem> list = (from i in items
			where i.Texts > 0
			orderby i.Texts descending
			select i).Take(n / 2).ToList();
		List<ExploreItem> list2 = items.Except(list).OrderBy((ExploreItem i) => i.Id, StringComparer.Ordinal).ToList();
		int num = Math.Min(n - list.Count, list2.Count);
		for (int num2 = 0; num2 < num; num2++)
		{
			list.Add(list2[(int)((long)num2 * (long)list2.Count / num)]);
		}
		return list;
	}

	private Sample Read(string id, ExploreItem item, Dictionary<string, Container> open)
	{
		try
		{
			bool flag = !id.Contains('|');
			string status;
			if (flag)
			{
				bool flag2 = item.Size > 16777216;
				if (!flag2)
				{
					status = item.Status;
					bool flag3 = ((status == "editable" || status == "container") ? true : false);
					flag2 = flag3;
				}
				flag = flag2;
			}
			if (flag)
			{
				return new Sample(Peek(id, 64), 0, new List<string>(), null);
			}
			flag = item.Size > 16777216;
			if (flag)
			{
				status = item.Status;
				bool flag2 = ((status == "unknown" || status == "packed-unknown") ? true : false);
				flag = !flag2;
			}
			if (flag)
			{
				return new Sample(Array.Empty<byte>(), 0, new List<string>(), null);
			}
			byte[] array = ExploredBytes(id, open);
			int texts = 0;
			List<string> list = new List<string>();
			status = item.Status;
			flag = ((status == "editable" || status == "container") ? true : false);
			if (!flag && array.Length <= 16777216)
			{
				FoundTexts foundTexts = TextScan.Find(array);
				if (foundTexts != null)
				{
					texts = foundTexts.Strings.Count;
					foreach (FoundString item2 in foundTexts.Strings.Take(3))
					{
						string text = TextScan.Codec(item2.Enc).GetString(array, item2.Offset, item2.Bytes);
						text = Regex.Replace(text.Replace("\r\n", "⏎").Replace("\n", "⏎"), "[\\x00-\\x1F]", "·");
						list.Add((text.Length > 80) ? (text.Substring(0, 80) + "…") : text);
					}
				}
			}
			return new Sample(array.AsSpan(0, Math.Min(64, array.Length)).ToArray(), texts, list, null);
		}
		catch (Exception ex)
		{
			return new Sample(Array.Empty<byte>(), 0, new List<string>(), ex.Message);
		}
	}

	private byte[] ExploredBytes(string id, Dictionary<string, Container> open)
	{
		int num = id.LastIndexOf('|');
		if (num < 0)
		{
			return ReadFile(id);
		}
		string text = id.Substring(0, num);
		if (!open.TryGetValue(text, out Container value))
		{
			if (open.Count >= 48)
			{
				foreach (Container value2 in open.Values)
				{
					(value2 as IDisposable)?.Dispose();
				}
				open.Clear();
			}
			value = (open[text] = ((!text.Contains('|')) ? ExploreOpen(text) : null) ?? OpenContainer(text, ExploredBytes(text, open)));
		}
		Container container2 = value;
		int num2 = num + 1;
		return container2.Get(id.Substring(num2, id.Length - num2));
	}

	private static string LogFormat(ExploreItem i)
	{
		string text = ((i.Format.Length > 0) ? i.Format : "Desconocido");
		bool flag = text != "Desconocido";
		if (!flag)
		{
			string status = i.Status;
			bool flag2 = ((status == "unknown" || status == "packed-unknown") ? true : false);
			flag = !flag2;
		}
		if (flag)
		{
			return text;
		}
		string text2 = (i.Id.Split('|').LastOrDefault((string s) => !s.StartsWith('@')) ?? i.Id).Split('/')[^1];
		int num = text2.LastIndexOf('.');
		if (num > 0)
		{
			int num2 = text2.Length - num;
			if (num2 > 1 && num2 <= 8)
			{
				string status = text2;
				num2 = num + 1;
				return text + " (." + status.Substring(num2, status.Length - num2).ToLowerInvariant() + ")";
			}
		}
		return text;
	}

	private static string KindName(Explorer.Kind k)
	{
		return k switch
		{
			Explorer.Kind.Text => "Texto", 
			Explorer.Kind.Image => "Imagen", 
			Explorer.Kind.Audio => "Audio", 
			Explorer.Kind.Video => Tr.T("Vídeo"), 
			_ => "Datos", 
		};
	}

	private static string Mb(long n)
	{
		if (n < 1048576)
		{
			if (n >= 1024)
			{
				return Tr.F("{0:N0} KB", (double)n / 1024.0);
			}
			return Tr.F("{0:N0} B", n);
		}
		return Tr.F("{0:N1} MB", (double)n / 1048576.0);
	}

	private static string Cell(string s)
	{
		return s.Replace("|", "\\|");
	}

	private static string Hex(byte[] d, int n)
	{
		return string.Join(' ', from b in d.Take(n)
			select b.ToString("X2"));
	}

	private static string Magic(byte[] d)
	{
		return Hex(d, 4) + " «" + new string((from b in d.Take(4)
			select (char)((b < 32 || b >= 127) ? 183 : b)).ToArray()) + "»";
	}

	private static string Dump(byte[] d)
	{
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i < d.Length; i += 16)
		{
			byte[] array = d.Skip(i).Take(16).ToArray();
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(4, 3, stringBuilder2);
			handler.AppendFormatted(i, "X4");
			handler.AppendLiteral("  ");
			handler.AppendFormatted<string>(Hex(array, 16), -47);
			handler.AppendLiteral("  ");
			handler.AppendFormatted(new string(array.Select((byte b) => (char)((b < 32 || b >= 127) ? 46 : b)).ToArray()));
			stringBuilder2.AppendLine(ref handler);
		}
		return stringBuilder.ToString();
	}

	private static string? Safe(Func<string?> f)
	{
		try
		{
			return f();
		}
		catch (Exception)
		{
			return null;
		}
	}

	private string Scrub(string s)
	{
		foreach (string item in from d in new string[3]
			{
				RomFs,
				Dir,
				Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
			}
			where !string.IsNullOrEmpty(d)
			orderby d.Length descending
			select d)
		{
			s = s.Replace(item, "<carpeta>", StringComparison.OrdinalIgnoreCase);
			s = s.Replace(item.Replace('\\', '/'), "<carpeta>", StringComparison.OrdinalIgnoreCase);
		}
		s = Regex.Replace(s, "\\b[A-Za-z]:[\\\\/][^\\s|»\"'<>]*", "<ruta>");
		string userName = Environment.UserName;
		if (userName.Length >= 3)
		{
			s = Regex.Replace(s, Regex.Escape(userName), "<usuario>", RegexOptions.IgnoreCase);
		}
		return s;
	}

	private static IFontFormat? FontFormatOf(byte[] data)
	{
		return FontFormats.FirstOrDefault((IFontFormat f) => f.Is(data));
	}

	public string? FontFormatName(string aid)
	{
		return FontFormatOf(RawData(aid) ?? ReadAsset(aid))?.Name;
	}

	private IFontFormat FontFormatFor(string aid, byte[] data)
	{
		return FontFormatOf(data) ?? throw new InvalidDataException(Tr.T("La app no sabe cambiar esta fuente: ") + FontName(aid));
	}

	private static bool Latin(char c)
	{
		switch (c)
		{
		case 'A':
		case 'B':
		case 'C':
		case 'D':
		case 'E':
		case 'F':
		case 'G':
		case 'H':
		case 'I':
		case 'J':
		case 'K':
		case 'L':
		case 'M':
		case 'N':
		case 'O':
		case 'P':
		case 'Q':
		case 'R':
		case 'S':
		case 'T':
		case 'U':
		case 'V':
		case 'W':
		case 'X':
		case 'Y':
		case 'Z':
		case 'a':
		case 'b':
		case 'c':
		case 'd':
		case 'e':
		case 'f':
		case 'g':
		case 'h':
		case 'i':
		case 'j':
		case 'k':
		case 'l':
		case 'm':
		case 'n':
		case 'o':
		case 'p':
		case 'q':
		case 'r':
		case 's':
		case 't':
		case 'u':
		case 'v':
		case 'w':
		case 'x':
		case 'y':
		case 'z':
			return true;
		default:
			return false;
		}
	}

	private GameFont DescribeUnknownFont(string aid, string indexed, bool changed)
	{
		return new GameFont(aid, FontName(aid), "?", indexed.Length, "?", MissingOf(indexed.ToHashSet()), changed, Tr.T("La app lee qué letras tiene, pero aún no sabe dibujarla ni cambiarla."), CanAddLetters: false, CanSpace: false, CanReplace: false, 0, 0);
	}

	public List<GameFont> GameFonts()
	{
		List<GameFont> list = new List<GameFont>();
		foreach (var (text3, text4) in Index?.Fonts ?? new Dictionary<string, string>())
		{
			try
			{
				GameFont gameFont = DescribeFont(text3, text4);
				FontPlan fontPlan = FontPlanOf(text3);
				list.Add(gameFont with
				{
					Modified = (gameFont.Modified || fontPlan != null),
					Choice = FontChoiceOf(text3),
					Plan = fontPlan
				});
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is KeyNotFoundException) ? true : false)
			{
				list.Add(new GameFont(text3, FontName(text3), Path.GetExtension(text3).TrimStart('.').ToUpperInvariant(), text4.Length, Tr.T("no se puede leer"), "", RawModified(text3), Tr.T("La app no puede abrir esta fuente: ") + ex.Message, CanAddLetters: false, CanSpace: false, CanReplace: false, 0, 0));
			}
		}
		return list.OrderBy((GameFont f) => f.Format).ThenBy((GameFont f) => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
	}

	private string FontName(string aid)
	{
		TextEntry textEntry = Index?.Texts.FirstOrDefault((TextEntry t) => t.Id == aid);
		if ((object)textEntry != null)
		{
			return textEntry.Name;
		}
		string[] array = aid.Split('|');
		string fileName = Path.GetFileName(((array[^1].StartsWith('@') && array.Length > 1) ? array[^2] : array[^1]).Replace('\\', '/'));
		string text = Language(aid);
		if (text == null)
		{
			return fileName;
		}
		return fileName + " · " + text;
	}

	private static string MissingOf(ICollection<char> have)
	{
		return new string(Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿").Where((char c) => !have.Contains(c)).ToArray());
	}

	private GameFont DescribeFont(string aid, string indexed)
	{
		byte[] data = RawData(aid) ?? ReadAsset(aid);
		bool changed = RawModified(aid);
		IFontFormat fontFormat = FontFormatOf(data);
		if (fontFormat != null)
		{
			return fontFormat.Describe(this, aid, indexed, data, changed) with
			{
				OwnsTexts = fontFormat.OwnsTexts
			};
		}
		return DescribeUnknownFont(aid, indexed, changed);
	}

	private string FontGlyphsPath(string aid)
	{
		return Path.Combine(FontsDir, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(aid))).Substring(0, 16) + ".glyphs");
	}

	private Dictionary<string, FontChoice> FontChoices()
	{
		if (!File.Exists(FontChoicesPath))
		{
			return new Dictionary<string, FontChoice>();
		}
		return JsonSerializer.Deserialize<Dictionary<string, FontChoice>>(File.ReadAllText(FontChoicesPath), Json) ?? new Dictionary<string, FontChoice>();
	}

	public FontChoice? FontChoiceOf(string aid)
	{
		return FontChoices().GetValueOrDefault(aid);
	}

	public Dictionary<char, GlyphArt>? FontOverride(string aid)
	{
		lock (overrideCache)
		{
			if (overrideCache.TryGetValue(aid, out Dictionary<char, GlyphArt> value))
			{
				return value;
			}
			string path = FontGlyphsPath(aid);
			if (!File.Exists(path))
			{
				return overrideCache[aid] = null;
			}
			using BinaryReader binaryReader = new BinaryReader(File.OpenRead(path));
			Dictionary<char, GlyphArt> dictionary2 = new Dictionary<char, GlyphArt>();
			for (int num = binaryReader.ReadUInt16(); num > 0; num--)
			{
				char key = (char)binaryReader.ReadUInt16();
				int left = binaryReader.ReadSByte();
				int glyph = binaryReader.ReadByte();
				int advance = binaryReader.ReadByte();
				int num2 = binaryReader.ReadByte();
				int num3 = binaryReader.ReadByte();
				dictionary2[key] = new GlyphArt(binaryReader.ReadBytes(num2 * num3 * 4), num2, num3, left, glyph, advance);
			}
			return overrideCache[aid] = dictionary2;
		}
	}

	public void SetFontOverride(string aid, FontChoice? choice, Dictionary<char, GlyphArt> glyphs)
	{
		Directory.CreateDirectory(FontsDir);
		using (BinaryWriter binaryWriter = new BinaryWriter(File.Create(FontGlyphsPath(aid))))
		{
			binaryWriter.Write((ushort)glyphs.Count);
			foreach (var (value, glyphArt2) in glyphs)
			{
				binaryWriter.Write((ushort)value);
				binaryWriter.Write((sbyte)Math.Clamp(glyphArt2.Left, -128, 127));
				binaryWriter.Write((byte)Math.Clamp(glyphArt2.Glyph, 0, 255));
				binaryWriter.Write((byte)Math.Clamp(glyphArt2.Advance, 0, 255));
				binaryWriter.Write((byte)glyphArt2.W);
				binaryWriter.Write((byte)glyphArt2.H);
				binaryWriter.Write(glyphArt2.Rgba);
			}
		}
		if (choice != null)
		{
			SetFontChoice(aid, choice);
		}
		lock (overrideCache)
		{
			overrideCache.Remove(aid);
		}
		Touch();
	}

	private void SetFontChoice(string aid, FontChoice? choice)
	{
		Dictionary<string, FontChoice> dictionary = FontChoices();
		if (choice == null)
		{
			dictionary.Remove(aid);
		}
		else
		{
			dictionary[aid] = choice;
		}
		Directory.CreateDirectory(FontsDir);
		SaveJson(FontChoicesPath, dictionary);
	}

	private Dictionary<string, FontPlan> FontPlans()
	{
		if (!File.Exists(FontPlansPath))
		{
			return new Dictionary<string, FontPlan>();
		}
		return JsonSerializer.Deserialize<Dictionary<string, FontPlan>>(File.ReadAllText(FontPlansPath), Json) ?? new Dictionary<string, FontPlan>();
	}

	public FontPlan? FontPlanOf(string aid)
	{
		return FontPlans().GetValueOrDefault(aid);
	}

	private void SetFontPlan(string aid, FontPlan? plan)
	{
		Dictionary<string, FontPlan> dictionary = FontPlans();
		if (plan == null)
		{
			dictionary.Remove(aid);
		}
		else
		{
			dictionary[aid] = plan;
		}
		Directory.CreateDirectory(FontsDir);
		SaveJson(FontPlansPath, dictionary);
	}

	public (List<GlyphTile> Tiles, int Free) FontTiles(string aid)
	{
		byte[] data = RawData(aid) ?? ReadAsset(aid);
		return FontFormatOf(data)?.Tiles(this, aid, data) ?? (new List<GlyphTile>(), 0);
	}

	public string FontMissingChars(string aid)
	{
		HashSet<char> hashSet = FontTiles(aid).Tiles.Select((GlyphTile t) => t.C).ToHashSet();
		Dictionary<char, GlyphArt> dictionary = FontOverride(aid);
		if (dictionary != null)
		{
			hashSet.UnionWith(dictionary.Keys);
		}
		string text = Language(aid);
		bool flag = FontFormatOf(RawData(aid) ?? ReadAsset(aid))?.OwnsTexts ?? false;
		SortedSet<char> sortedSet = new SortedSet<char>();
		foreach (TextEntry item in Index?.Texts ?? new List<TextEntry>())
		{
			bool num;
			if (!flag)
			{
				if (text != null)
				{
					string text2 = Language(item.Id);
					if (text2 != null)
					{
						num = text2 != text;
						goto IL_00e1;
					}
				}
				goto IL_00e6;
			}
			num = item.Id != aid;
			goto IL_00e1;
			IL_00e1:
			if (num)
			{
				continue;
			}
			goto IL_00e6;
			IL_00e6:
			foreach (PageInfo item2 in TextPages(item.Id))
			{
				if (item2.Translation == null)
				{
					continue;
				}
				string text3 = Msbt.Visible(item2.Translation);
				foreach (char c in text3)
				{
					if (!char.IsWhiteSpace(c) && !hashSet.Contains(c) && (c < '!' || c > '~' || !hashSet.Contains((char)(c + 65248))) && (!flag || !FontEdit.CanDraw(c, hashSet)))
					{
						sortedSet.Add(c);
					}
				}
			}
		}
		return new string(sortedSet.ToArray());
	}

	public int ApplyFontPlan(string aid, FontPlan plan, Dictionary<char, GlyphArt>? drawn)
	{
		int result = FontFormatFor(aid, RawData(aid) ?? ReadAsset(aid)).AddLetters(this, aid, plan, drawn);
		SetFontPlan(aid, plan);
		Touch();
		lock (fontCache)
		{
			fontCache.Clear();
			return result;
		}
	}

	public int CopyFontPlan(string from, string to)
	{
		FontPlan plan = FontPlanOf(from);
		if ((object)plan == null)
		{
			return 0;
		}
		HashSet<char> have = FontTiles(to).Tiles.Select((GlyphTile t) => t.C).ToHashSet();
		Dictionary<char, GlyphArt>? dictionary = FontOverride(from);
		Dictionary<char, GlyphArt> dictionary2 = ((dictionary != null) ? dictionary.Where((KeyValuePair<char, GlyphArt> g) => plan.Add.Contains(g.Key)).ToDictionary((KeyValuePair<char, GlyphArt> g) => g.Key, (KeyValuePair<char, GlyphArt> g) => g.Value) : null);
		if (dictionary2 != null && dictionary2.Count > 0 && FontCells(to).CellH != dictionary2.First().Value.H)
		{
			dictionary2 = null;
		}
		return ApplyFontPlan(to, new FontPlan(new string(plan.Add.Where((char c) => !have.Contains(c)).ToArray()), new string(plan.Remove.Where(have.Contains).ToArray())), dictionary2);
	}

	public (byte[] Rgba, int W, int H)? FontSample(string aid, string text, int maxW = 400, Dictionary<char, GlyphArt>? preview = null, bool original = false, FontPlan? plan = null)
	{
		byte[] data = (original ? ReadAsset(aid) : (RawData(aid) ?? ReadAsset(aid)));
		text = text.Replace("\r\n", "\n");
		return FontFormatOf(data)?.Sample(this, aid, data, text, maxW, preview, original, plan);
	}

	public int FontSpacing(string aid, int delta)
	{
		FontEdit fontEdit = new FontEdit(RawData(aid) ?? ReadAsset(aid));
		int num = fontEdit.Spacing(delta);
		if (num > 0)
		{
			SetRaw(aid, fontEdit.Build());
			lock (fontCache)
			{
				fontCache.Clear();
			}
		}
		return num;
	}

	public int ReplaceFontLetters(string aid, IEnumerable<char> chars, Func<char, (byte[] Rgba, sbyte Left, byte Glyph, byte Advance)?> draw)
	{
		FontEdit fontEdit = new FontEdit(RawData(aid) ?? ReadAsset(aid));
		int num = fontEdit.Redraw(chars, draw);
		if (num > 0)
		{
			SetRaw(aid, fontEdit.Build());
			lock (fontCache)
			{
				fontCache.Clear();
			}
		}
		return num;
	}

	public List<string> FontTwins(string aid)
	{
		if (Index == null)
		{
			return new List<string>();
		}
		string h = Hash(aid);
		return Index.Fonts.Keys.Where((string k) => k != aid && Path.GetExtension(k) == Path.GetExtension(aid) && Hash(k) == h).ToList();
		string Hash(string a)
		{
			try
			{
				return Convert.ToHexString(SHA1.HashData(ReadAsset(a)));
			}
			catch (Exception)
			{
				return a;
			}
		}
	}

	public int ApplyFontChoice(string aid, FontChoice choice, Dictionary<char, GlyphArt> glyphs)
	{
		IFontFormat fontFormat = FontFormatFor(aid, ReadAsset(aid));
		if (fontFormat.OwnsTexts)
		{
			SetFontOverride(aid, choice, glyphs);
			return glyphs.Count;
		}
		RevertFont(aid);
		int num = fontFormat.Redraw(this, aid, glyphs);
		if (num > 0)
		{
			SetFontChoice(aid, choice);
		}
		lock (fontCache)
		{
			fontCache.Clear();
			return num;
		}
	}

	public (int CellW, int CellH, int Baseline, List<char> Chars) FontCells(string aid)
	{
		byte[] data = ReadAsset(aid);
		return FontFormatFor(aid, data).Cells(this, aid, data);
	}

	public FontNeeds FontNeedsOf(string aid)
	{
		string used = FontMissingChars(aid);
		string source = "";
		try
		{
			source = DescribeFont(aid, Index?.Fonts.GetValueOrDefault(aid) ?? "").Missing;
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is KeyNotFoundException) ? true : false)
		{
		}
		int free = 0;
		try
		{
			free = FontTiles(aid).Free;
		}
		catch (Exception ex2) when ((ex2 is InvalidDataException || ex2 is IndexOutOfRangeException || ex2 is ArgumentException || ex2 is KeyNotFoundException) ? true : false)
		{
		}
		Dictionary<char, GlyphArt> drawn = FontOverride(aid);
		string planned = FontPlanOf(aid)?.Add ?? "";
		string overflow = "";
		int sizeOver = 0;
		bool compacted = false;
		try
		{
			(overflow, sizeOver, compacted) = FontFormatOf(RawData(aid) ?? ReadAsset(aid))?.Limits(this, aid) ?? ("", 0, false);
		}
		catch (Exception ex3) when ((ex3 is InvalidDataException || ex3 is IndexOutOfRangeException || ex3 is ArgumentException || ex3 is KeyNotFoundException) ? true : false)
		{
		}
		return new FontNeeds(used, new string(source.Where((char c) =>
		{
			if (!used.Contains(c))
			{
				Dictionary<char, GlyphArt> dictionary = drawn;
				if (dictionary == null || !dictionary.ContainsKey(c))
				{
					return !planned.Contains(c);
				}
			}
			return false;
		}).ToArray()), free, overflow, sizeOver, compacted);
	}

	public List<(string Name, int KbOver)> SizeProblems()
	{
		List<(string, int)> list = new List<(string, int)>();
		foreach (GameFont item in from f in GameFonts()
			where f.OwnsTexts
			select f)
		{
			FontNeeds fontNeeds = FontNeedsOf(item.Id);
			if ((object)fontNeeds != null && fontNeeds.SizeOver > 0)
			{
				list.Add((item.Name, (fontNeeds.SizeOver + 1023) / 1024));
			}
		}
		return list;
	}

	public (int Added, string Letters, string Unresolved) FontAutoFix(string aid, Func<string, Dictionary<char, GlyphArt>?>? draw)
	{
		string used = FontNeedsOf(aid).Used;
		if (used.Length == 0)
		{
			return (Added: 0, Letters: "", Unresolved: "");
		}
		HashSet<char> have = FontTiles(aid).Tiles.Select((GlyphTile t) => t.C).ToHashSet();
		Dictionary<char, GlyphArt> dictionary = FontOverride(aid);
		if (dictionary != null)
		{
			have.UnionWith(dictionary.Keys);
		}
		string own = new string(used.Where((char c) => FontEdit.CanDraw(c, have)).ToArray());
		string rest = new string(used.Where((char c) => !own.Contains(c)).ToArray());
		Dictionary<char, GlyphArt> dictionary2 = ((rest.Length <= 0) ? null : draw?.Invoke(rest));
		string fixedLetters = own + ((dictionary2 == null) ? "" : new string(dictionary2.Keys.Where((char c) => rest.Contains(c)).ToArray()));
		string item = new string(used.Where((char c) => !fixedLetters.Contains(c)).ToArray());
		if (fixedLetters.Length == 0)
		{
			return (Added: 0, Letters: "", Unresolved: item);
		}
		FontPlan fontPlan = FontPlanOf(aid);
		return (Added: ApplyFontPlan(aid, new FontPlan(new string((fontPlan?.Add + fixedLetters).Distinct().ToArray()), fontPlan?.Remove ?? ""), dictionary2), Letters: fixedLetters, Unresolved: item);
	}

	public string? FontSampleText(string aid, int lines = 3)
	{
		bool flag = FontFormatOf(RawData(aid) ?? ReadAsset(aid))?.OwnsTexts ?? false;
		string text = Language(aid);
		List<(int, string)> list = new List<(int, string)>();
		foreach (TextEntry item in Index?.Texts ?? new List<TextEntry>())
		{
			bool num;
			if (!flag)
			{
				if (text != null)
				{
					string text2 = Language(item.Id);
					if (text2 != null)
					{
						num = text2 != text;
						goto IL_0093;
					}
				}
				goto IL_0098;
			}
			num = item.Id != aid;
			goto IL_0093;
			IL_0093:
			if (num)
			{
				continue;
			}
			goto IL_0098;
			IL_0098:
			foreach (PageInfo item2 in TextPages(item.Id))
			{
				if (!string.IsNullOrWhiteSpace(item2.Translation))
				{
					string text3 = new string(Msbt.Visible(item2.Translation).ToArray()).Replace("\r", "").Trim();
					int length = text3.Length;
					bool flag2 = ((length < 4 || length > 70) ? true : false);
					if (!flag2 && !text3.Contains('\n'))
					{
						list.Add((text3.Count(Tr.T("ñÑ¿¡áéíóúüÁÉÍÓÚÜçàêß").Contains), text3));
					}
				}
			}
		}
		List<string> list2 = list.OrderByDescending(((int Score, string Text) p) => p.Score).ThenBy(((int Score, string Text) p) => p.Text.Length).Select(((int Score, string Text) p) => p.Text)
			.Distinct()
			.Take(lines)
			.ToList();
		if (list2.Count != 0)
		{
			return string.Join("\n", list2);
		}
		return null;
	}

	public void RevertFont(string aid)
	{
		if (File.Exists(FontGlyphsPath(aid)))
		{
			File.Delete(FontGlyphsPath(aid));
			Touch();
		}
		lock (overrideCache)
		{
			overrideCache.Remove(aid);
		}
		if (FontChoiceOf(aid) != null)
		{
			SetFontChoice(aid, null);
		}
		if (FontPlanOf(aid) != null)
		{
			SetFontPlan(aid, null);
			Touch();
		}
		try
		{
			FontFormatOf(ReadAsset(aid))?.Revert(this, aid);
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IOException || ex is KeyNotFoundException || ex is ArgumentException || ex is InvalidOperationException) ? true : false)
		{
		}
		if (RawModified(aid))
		{
			RevertRaw(aid);
		}
		lock (fontCache)
		{
			fontCache.Clear();
		}
	}

	public ImportPlan PlanImport(string folder, Progress? p = null)
	{
		string root = (Directory.Exists(Path.Combine(folder, "romfs")) ? Path.Combine(folder, "romfs") : folder);
		if (string.Equals(Path.GetFullPath(root).TrimEnd('\\'), Path.GetFullPath(RomFs).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException(Tr.T("Esa carpeta es la romfs original de este proyecto: elige la carpeta traducida."));
		}
		ImportPlan plan = new ImportPlan
		{
			Folder = root
		};
		Dictionary<string, string> textIds = Index.Texts.ToDictionary((TextEntry t) => t.Id, (TextEntry t) => t.Name);
		Dictionary<string, string> imageIds = Index.Images.ToDictionary((ImageEntry t) => t.Id, (ImageEntry t) => t.Name);
		Dictionary<string, string> audioIds = Index.Audio.ToDictionary((AudioEntry t) => t.Id, (AudioEntry t) => t.Name);
		Dictionary<string, Dictionary<string, string>> mine;
		lock (gate)
		{
			mine = Texts.ToDictionary((KeyValuePair<string, Dictionary<string, string>> k) => k.Key, (KeyValuePair<string, Dictionary<string, string>> k) => new Dictionary<string, string>(k.Value));
		}
		List<string> list = (from f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
			select Path.GetRelativePath(root, f).Replace('\\', '/')).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		for (int num = 0; num < list.Count; num++)
		{
			string text = list[num];
			p?.Invoke((double)num / (double)Math.Max(1, list.Count), Tr.T("Comparando ") + text);
			plan.FilesScanned++;
			byte[] array = File.ReadAllBytes(Path.Combine(root, text.Replace('/', Path.DirectorySeparatorChar)));
			if (!File.Exists(Abs(text)))
			{
				plan.FilesAdded++;
				Binary("archivo", text, text + Tr.T(" (nuevo)"), array, RawData(text), Tr.T("(tu versión)"));
				continue;
			}
			byte[] array2 = ReadFile(text);
			if (((ReadOnlySpan<byte>)array2.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)array))
			{
				plan.FilesSame++;
				continue;
			}
			plan.FilesChanged++;
			Asset(text, array2, array);
		}
		p?.Invoke(1.0, "Listo");
		return plan;
		void Add(ImportItem it, bool conflict)
		{
			(conflict ? plan.Conflicts : plan.New).Add(it);
		}
		void Asset(string aid, byte[] orig, byte[] imp)
		{
			string obj = aid.Split('|')[^1];
			string text2 = Path.GetExtension(obj).ToLowerInvariant();
			string text3 = obj.Split('/')[^1];
			if (textIds.ContainsKey(aid) || text2 == ".gmd")
			{
				Gmds(aid, orig, imp);
			}
			else if (imageIds.ContainsKey(aid))
			{
				try
				{
					new Tex(imp);
				}
				catch
				{
					plan.Notes.Add(text3 + Tr.T(": imagen no válida"));
					return;
				}
				Binary("imagen", aid, imageIds[aid], imp, ImageModified(aid) ? File.ReadAllBytes(ImgPath(aid)) : null, Tr.T("(tu imagen editada)"));
			}
			else if (audioIds.ContainsKey(aid))
			{
				try
				{
					new Mca(imp);
				}
				catch
				{
					plan.Notes.Add(text3 + Tr.T(": audio no válido"));
					return;
				}
				Binary("audio", aid, audioIds[aid], imp, AudioModified(aid) ? File.ReadAllBytes(AudioPath(aid)) : null, Tr.T("(tu audio editado)"));
			}
			else if (text2 == ".arc" && !aid.Contains('|'))
			{
				Arc arc;
				Arc arc2;
				try
				{
					arc = new Arc(orig);
					arc2 = new Arc(imp);
				}
				catch
				{
					Binary("archivo", aid, text3, imp, RawData(aid), Tr.T("(tu versión)"));
					return;
				}
				Dictionary<string, Arc.Entry> e0 = (from entry in arc.Entries
					group entry by entry.Path).ToDictionary((IGrouping<string, Arc.Entry> g) => g.Key, (IGrouping<string, Arc.Entry> g) => g.First());
				if (arc2.Entries.Count == arc.Entries.Count && !arc2.Entries.Any((Arc.Entry entry) => !e0.ContainsKey(entry.Path)))
				{
					foreach (Arc.Entry entry in arc2.Entries)
					{
						if (!((ReadOnlySpan<byte>)entry.Data.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)e0[entry.Path].Data))
						{
							Asset(aid + "|" + entry.Path, e0[entry.Path].Data, entry.Data);
						}
					}
					return;
				}
				plan.Notes.Add(text3 + Tr.T(": el .arc tiene otras entradas, se importa entero"));
				Binary("archivo", aid, text3, imp, RawData(aid), Tr.T("(tu versión)"));
			}
			else
			{
				Binary("archivo", aid, text3, imp, RawData(aid), Tr.T("(tu versión)"));
			}
		}
		void Binary(string kind, string aid, string name, byte[] data, byte[]? current, string mineLabel)
		{
			if (current == null)
			{
				Add(new ImportItem
				{
					Kind = kind,
					Aid = aid,
					Name = name,
					Data = data
				}, conflict: false);
			}
			else if (((ReadOnlySpan<byte>)current.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)data))
			{
				plan.AlreadySame++;
			}
			else
			{
				Add(new ImportItem
				{
					Kind = kind,
					Aid = aid,
					Name = name,
					Data = data,
					Mine = mineLabel
				}, conflict: true);
			}
		}
		void Gmds(string aid, byte[] orig, byte[] imp)
		{
			Gmd gmd;
			Gmd gmd2;
			try
			{
				gmd = new Gmd(orig);
				gmd2 = new Gmd(imp);
			}
			catch (InvalidDataException)
			{
				plan.Notes.Add(aid + Tr.T(": no se pudo leer el texto"));
				return;
			}
			string valueOrDefault = textIds.GetValueOrDefault(aid, aid.Split('|')[^1].Split('/')[^1]);
			if (gmd.Sections.Count != gmd2.Sections.Count)
			{
				plan.PagesUnmapped += gmd.Sections.Sum((string s) => Gmd.Pages(s).Count());
				plan.Notes.Add(Tr.F("{0}: tiene otro número de mensajes ({1} en vez de {2}), no se puede casar página a página", valueOrDefault, gmd2.Sections.Count, gmd.Sections.Count));
			}
			else
			{
				mine.TryGetValue(aid, out Dictionary<string, string> value);
				int num2 = 0;
				for (int num3 = 0; num3 < gmd.Sections.Count; num3++)
				{
					string text2 = gmd.Sections[num3];
					string text3 = gmd2.Sections[num3];
					List<(int, int)> list2 = Gmd.Pages(text2).ToList();
					List<(int, int)> list3 = Gmd.Pages(text3).ToList();
					if (list2.Count != list3.Count)
					{
						plan.PagesUnmapped += list2.Count;
						num2++;
					}
					else
					{
						for (int num4 = 0; num4 < list2.Count; num4++)
						{
							int item = list2[num4].Item1;
							string text4 = text2.Substring(item, list2[num4].Item2 - item);
							item = list3[num4].Item1;
							string text5 = text3.Substring(item, list3[num4].Item2 - item);
							if (text4 == text5)
							{
								plan.PagesSame++;
							}
							else
							{
								string text6 = $"{num3}:{num4}";
								string text7 = text5.Replace("\r\n", "\n").Replace("\n", "\r\n");
								string text8 = ((value != null && value.TryGetValue(text6, out var value2)) ? value2 : null);
								if (text8 == text7)
								{
									plan.AlreadySame++;
								}
								else
								{
									Add(new ImportItem
									{
										Kind = "texto",
										Aid = aid,
										Key = text6,
										Name = valueOrDefault + " · " + text6,
										Text = text7,
										Original = text4,
										Mine = text8
									}, text8 != null);
								}
							}
						}
					}
				}
				if (num2 > 0)
				{
					plan.Notes.Add(Tr.F("{0}: {1} mensaje(s) con otro número de páginas, no importados", valueOrDefault, num2));
				}
			}
		}
	}

	public ImportResult ApplyImport(ImportPlan plan, Progress? p = null)
	{
		List<ImportItem> list = plan.New.Concat(plan.Conflicts.Where((ImportItem c) => c.UseTheirs)).ToList();
		lock (gate)
		{
			foreach (ImportItem item in list.Where((ImportItem i) => i.Kind == "texto"))
			{
				if (!Texts.TryGetValue(item.Aid, out Dictionary<string, string> value))
				{
					value = (Texts[item.Aid] = new Dictionary<string, string>());
				}
				value[item.Key] = item.Text;
				ClearDraftLocked(item.Aid, item.Key);
			}
			SaveJson(Path.Combine(Dir, "texts.json"), Texts);
		}
		foreach (ImportItem item in list.Where((ImportItem i) => i.Kind == "texto"))
		{
			Remember(item.Aid, item.Key);
		}
		int num = 0;
		foreach (ImportItem item2 in list.Where((ImportItem i) => i.Kind != "texto"))
		{
			p?.Invoke((double)num++ / (double)Math.Max(1, list.Count), Tr.T("Guardando ") + item2.Name);
			string kind = item2.Kind;
			if (!(kind == "imagen"))
			{
				if (kind == "audio")
				{
					Directory.CreateDirectory(Path.Combine(Dir, "audio"));
					File.WriteAllBytes(AudioPath(item2.Aid), item2.Data);
				}
				else
				{
					SetRawNoTouch(item2.Aid, item2.Data);
				}
			}
			else
			{
				Directory.CreateDirectory(Path.Combine(Dir, "images"));
				File.WriteAllBytes(ImgPath(item2.Aid), item2.Data);
			}
		}
		lock (gmdCache)
		{
			gmdCache.Clear();
		}
		if (list.Count > 0)
		{
			Touch();
		}
		int num2 = Enumerable.Count(plan.Conflicts, (ImportItem c) => c.UseTheirs);
		return new ImportResult(Enumerable.Count(list, (ImportItem i) => i.Kind == "texto"), Enumerable.Count(list, (ImportItem i) => i.Kind == "imagen"), Enumerable.Count(list, (ImportItem i) => i.Kind == "audio"), Enumerable.Count(list, (ImportItem i) => i.Kind == "archivo"), num2, plan.Conflicts.Count - num2);
	}

	private static List<(string W, int At)> Words(string seg)
	{
		string text = seg.ToLowerInvariant();
		int num = text.LastIndexOf('.');
		if (num > 0 && text.Length - num <= 8)
		{
			text = text.Substring(0, num);
		}
		return (from m in Word.Matches(text)
			select (Value: m.Value, Index: m.Index)).ToList();
	}

	private static (string Name, int At, int Len)? FindLang(string seg)
	{
		(string, int, int, bool)? tuple = FindMark(seg);
		if (tuple.HasValue)
		{
			(string, int, int, bool) valueOrDefault = tuple.GetValueOrDefault();
			return (valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3);
		}
		return null;
	}

	private static (string Name, int At, int Len, bool Region)? FindMark(string seg)
	{
		string text = seg.ToLowerInvariant();
		(string, string)[] langWords = LangWords;
		for (int i = 0; i < langWords.Length; i++)
		{
			(string, string) tuple = langWords[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			int num = text.IndexOf(item, StringComparison.Ordinal);
			if (num >= 0)
			{
				return (item2, num, item.Length, false);
			}
		}
		List<(string, int)> list = Words(seg);
		(string, int, int)? tuple2 = null;
		(string, int, int)? tuple3 = null;
		for (int j = 0; j < list.Count; j++)
		{
			(string, int) tuple4 = list[j];
			string item3 = tuple4.Item1;
			int item4 = tuple4.Item2;
			bool flag = j == list.Count - 1;
			if (item3.Length == 3 && (flag || j == 0) && LangCodes.TryGetValue(item3, out string value))
			{
				tuple2 = (value, item4, 3);
				continue;
			}
			if (flag && item3.Length == 2 && LangCodes.TryGetValue(item3, out string value2))
			{
				tuple2 = (value2, item4, 2);
				continue;
			}
			if (flag)
			{
				Match match = RegionLang.Match(item3);
				if (match != null && match.Success)
				{
					tuple2 = (LangCodes[match.Groups[2].Value], item4, item3.Length);
					continue;
				}
			}
			if (flag && EnglishRegions.Contains(item3))
			{
				tuple3 = (Tr.T("Inglés"), item4, item3.Length);
			}
		}
		if (tuple2.HasValue)
		{
			var (item5, item6, item7) = tuple2.GetValueOrDefault();
			return (item5, item6, item7, false);
		}
		if (tuple3.HasValue)
		{
			var (item8, item9, item10) = tuple3.GetValueOrDefault();
			return (item8, item9, item10, true);
		}
		return null;
	}

	private static IEnumerable<(string Seg, int Start)> Segments(string aid)
	{
		int num = 0;
		for (int i = 0; i <= aid.Length; i++)
		{
			if (i == aid.Length || aid[i] == '/' || aid[i] == '|')
			{
				int num2 = num;
				yield return (Seg: aid.Substring(num2, i - num2), Start: num);
				num = i + 1;
			}
		}
	}

	private static (string Name, int At, int Len)? MarkOf(string aid)
	{
		(string, int, int)? result = null;
		foreach (var item3 in Segments(aid))
		{
			string item = item3.Seg;
			int item2 = item3.Start;
			(string, int, int, bool)? tuple = FindMark(item);
			if (tuple.HasValue)
			{
				(string, int, int, bool) valueOrDefault = tuple.GetValueOrDefault();
				if (!valueOrDefault.Item4)
				{
					return (valueOrDefault.Item1, item2 + valueOrDefault.Item2, valueOrDefault.Item3);
				}
				(string, int, int) valueOrDefault2 = result.GetValueOrDefault();
				if (!result.HasValue)
				{
					valueOrDefault2 = (valueOrDefault.Item1, item2 + valueOrDefault.Item2, valueOrDefault.Item3);
					result = valueOrDefault2;
				}
			}
		}
		return result;
	}

	public static string? LangOf(string aid)
	{
		return MarkOf(aid)?.Name;
	}

	private Dictionary<string, (string Name, int At, int Len)> TwinMarks()
	{
		ProjectIndex index = Index;
		if (index == null)
		{
			return new Dictionary<string, (string, int, int)>();
		}
		if (twins != null && twinsFor == index)
		{
			return twins;
		}
		Dictionary<string, List<(string, string, int)>> dictionary = new Dictionary<string, List<(string, string, int)>>(StringComparer.Ordinal);
		foreach (string item9 in index.Texts.Select((TextEntry t) => t.Id).Concat(index.Audio.Select((AudioEntry a) => a.Id)).Concat(index.Images.Select((ImageEntry i) => i.Id))
			.Concat(index.Video.Select((VideoEntry v) => v.Id)))
		{
			foreach (var item10 in Segments(item9))
			{
				string item = item10.Seg;
				int item2 = item10.Start;
				List<(string, int)> list = Words(item);
				for (int num = 0; num < list.Count; num++)
				{
					if (num != 0 && num != list.Count - 1)
					{
						continue;
					}
					(string, int) tuple = list[num];
					string item3 = tuple.Item1;
					int item4 = tuple.Item2;
					int length = item3.Length;
					bool flag = ((length < 2 || length > 3) ? true : false);
					if (!flag && item3.All(char.IsAsciiLetter))
					{
						int num2 = item2 + item4;
						string text = ((num == 0) ? "<" : ">");
						string text2 = item9.Substring(0, num2).ToLowerInvariant();
						string text3 = item9;
						length = num2 + item3.Length;
						string key = text + text2 + "\u0001" + text3.Substring(length, text3.Length - length).ToLowerInvariant();
						if (!dictionary.TryGetValue(key, out var value))
						{
							value = (dictionary[key] = new List<(string, string, int)>());
						}
						value.Add((item9, item3, num2));
					}
				}
			}
		}
		Dictionary<string, (string, int, int)> dictionary2 = new Dictionary<string, (string, int, int)>(StringComparer.Ordinal);
		foreach (List<(string, string, int)> value2 in dictionary.Values)
		{
			List<string> list3 = value2.Select(((string Aid, string W, int At) x) => x.W).Distinct().ToList();
			if (list3.Count < 2 || Enumerable.Count(list3, (string c) => LangCodes.ContainsKey(c) || EnglishRegions.Contains(c)) < 2)
			{
				continue;
			}
			foreach (var item11 in value2)
			{
				string item5 = item11.Item1;
				string item6 = item11.Item2;
				int item7 = item11.Item3;
				string item8 = LangCodes.GetValueOrDefault(item6) ?? (EnglishRegions.Contains(item6) ? Tr.T("Inglés") : null) ?? MoreCodes.GetValueOrDefault(item6) ?? (Tr.T("Idioma «") + item6.ToUpperInvariant() + "»");
				dictionary2.TryAdd(item5, (item8, item7, item6.Length));
			}
		}
		twinsFor = index;
		return twins = dictionary2;
	}

	private (string Name, int At, int Len)? MarkIn(string aid)
	{
		(string, int, int)? result = MarkOf(aid);
		if (!result.HasValue)
		{
			if (!TwinMarks().TryGetValue(aid, out (string, int, int) value))
			{
				return null;
			}
			return value;
		}
		return result;
	}

	private string LangKey(string aid)
	{
		string text = LangFolderOf(aid);
		string text2;
		int length;
		if (text != null)
		{
			string[] array = new string[5]
			{
				"{L}",
				text.Length.ToString(),
				null,
				null,
				null
			};
			text2 = aid;
			length = text.Length;
			array[2] = text2.Substring(length, text2.Length - length);
			array[3] = "\n";
			array[4] = LangFolderParent(text);
			return string.Concat(array);
		}
		StringBuilder stringBuilder = new StringBuilder();
		bool flag = false;
		foreach (var (text3, num) in Segments(aid))
		{
			if (num > 0)
			{
				stringBuilder.Append(aid[num - 1]);
			}
			(string, int, int)? tuple2 = FindLang(text3);
			if (tuple2.HasValue)
			{
				(string, int, int) valueOrDefault = tuple2.GetValueOrDefault();
				StringBuilder stringBuilder2 = stringBuilder.Append(text3.Substring(0, valueOrDefault.Item2)).Append("{L}");
				text2 = text3;
				length = valueOrDefault.Item2 + valueOrDefault.Item3;
				stringBuilder2.Append(text2.Substring(length, text2.Length - length));
				flag = true;
			}
			else
			{
				stringBuilder.Append(text3);
			}
		}
		if (flag)
		{
			return stringBuilder.ToString();
		}
		if (!TwinMarks().TryGetValue(aid, out (string, int, int) value))
		{
			return aid;
		}
		string text4 = aid.Substring(0, value.Item2);
		text2 = aid;
		length = value.Item2 + value.Item3;
		return text4 + "{L}" + text2.Substring(length, text2.Length - length);
	}

	private static string LangFolderParent(string folder)
	{
		if (!folder.Contains('/'))
		{
			return "";
		}
		return folder.Substring(0, folder.LastIndexOf('/'));
	}

	private string? LangFolderOf(string aid)
	{
		Dictionary<string, string> dictionary = Index?.LangFolders;
		if (dictionary == null || dictionary.Count == 0)
		{
			return null;
		}
		string[] array = aid.Split('|')[0].Split('/');
		for (int num = array.Length - 1; num >= 1; num--)
		{
			string text = string.Join('/', array[..num]);
			if (dictionary.ContainsKey(text))
			{
				return text;
			}
		}
		return null;
	}

	public string? LanguageOf(string aid)
	{
		string text = LangFolderOf(aid);
		if (text == null)
		{
			return MarkIn(aid)?.Name;
		}
		return Index.LangFolders[text];
	}

	public static string? GuessLanguage(string text)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		string[] array = text.Split('\n');
		foreach (string text2 in array)
		{
			int num = 0;
			int num2 = 0;
			int num3 = 0;
			string text3 = text2;
			int num4 = 0;
			while (num4 < text3.Length)
			{
				char c = text3[num4];
				if (c >= '一')
				{
					if (c <= '鿿')
					{
						goto IL_005f;
					}
				}
				else if (c >= '\u3040' && c <= 'ヿ')
				{
					goto IL_005f;
				}
				bool flag = false;
				goto IL_0067;
				IL_0067:
				if (flag)
				{
					num++;
				}
				else if (c >= '가' && c <= '\ud7af')
				{
					num2++;
				}
				else if (char.IsLetter(c))
				{
					num3++;
				}
				num4++;
				continue;
				IL_005f:
				flag = true;
				goto IL_0067;
			}
			string text4 = null;
			if (num >= 2 && num * 3 >= num + num3)
			{
				text4 = Tr.T("Japonés");
			}
			else if (num2 >= 2 && num2 * 3 >= num2 + num3)
			{
				text4 = "Coreano";
			}
			else
			{
				List<string> words = (from m in Regex.Matches(text2.ToLowerInvariant(), "\\p{L}+")
					select m.Value).ToList();
				List<(string, int)> list = (from s in StopWords
					select (Name: s.Name, Score: Enumerable.Count(words, (string w) => s.Words.Contains(w))) into s
					orderby s.Score descending
					select s).ToList();
				if (list[0].Item2 > 0 && list[0].Item2 > list[1].Item2)
				{
					text4 = list[0].Item1;
				}
			}
			if (text4 != null)
			{
				dictionary[text4] = dictionary.GetValueOrDefault(text4) + 1;
			}
		}
		List<KeyValuePair<string, int>> list2 = dictionary.OrderByDescending((KeyValuePair<string, int> x) => x.Value).ToList();
		if (list2.Count == 0 || list2[0].Value < 3)
		{
			return null;
		}
		if (list2.Count != 1 && !((double)list2[0].Value >= (double)list2[1].Value * 1.5))
		{
			return null;
		}
		return list2[0].Key;
	}

	private Dictionary<string, string> DetectLangFolders()
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		foreach (IGrouping<string, string> item3 in (from id in Index.Texts.Select((TextEntry t) => t.Id).Concat(Index.Audio.Select((AudioEntry a) => a.Id)).Concat(Index.Video.Select((VideoEntry v) => v.Id))
			select id.Split('|')[0] into p
			select (!p.Contains('/')) ? "" : p.Substring(0, p.LastIndexOf('/')) into d
			where d.Length > 0
			select d).SelectMany((string d) =>
		{
			string[] s = d.Split('/');
			return from i in Enumerable.Range(1, s.Length)
				select string.Join('/', s[..i]);
		}).Distinct().ToList()
			.Where((string d) =>
			{
				string text = d.Split('/')[^1];
				return text != null && text.Length == 1 && char.IsLetter(text[0]);
			})
			.GroupBy(LangFolderParent))
		{
			if (item3.Count() < 2 || item3.Key.Length == 0)
			{
				continue;
			}
			Dictionary<string, (string, int)> dictionary2 = new Dictionary<string, (string, int)>();
			foreach (string dir in item3)
			{
				StringBuilder stringBuilder = new StringBuilder();
				foreach (TextEntry item4 in (from t in Index.Texts
					where t.Id.StartsWith(dir + "/", StringComparison.Ordinal) && t.Pages > 0
					orderby t.Pages descending
					select t).Take(40))
				{
					try
					{
						foreach (PageInfo item5 in TextPages(item4.Id).Take(40))
						{
							stringBuilder.Append(Regex.Replace(item5.Original, "<[^<>]*>", " ")).Append('\n');
						}
					}
					catch (Exception)
					{
					}
					if (stringBuilder.Length > 30000)
					{
						break;
					}
				}
				dictionary2[dir] = (GuessLanguage(stringBuilder.ToString()), stringBuilder.Length);
			}
			bool flag = item3.Count() >= 3 && dictionary2.Values.Select(((string Text, int Sample) x) => x.Text).Distinct().Count() == 1;
			foreach (string item6 in item3)
			{
				string valueOrDefault = LetterCodes.GetValueOrDefault(char.ToUpperInvariant(item6[item6.Length - 1]));
				(string, int) tuple = dictionary2[item6];
				string item = tuple.Item1;
				int item2 = tuple.Item2;
				dictionary[item6] = (flag ? null : item) ?? ((flag || item2 < 200) ? valueOrDefault : null) ?? (Tr.T("Idioma desconocido (carpeta ") + item6.Split('/')[^1] + ")");
			}
		}
		return dictionary;
	}

	public List<GameLanguage> GameLanguages()
	{
		if (Index == null)
		{
			return new List<GameLanguage>();
		}
		Dictionary<string, (int T, int P, int A, int V)> o = new Dictionary<string, (int, int, int, int)>();
		foreach (TextEntry text3 in Index.Texts)
		{
			Count(text3.Id, 1, text3.Pages, 0, 0);
		}
		foreach (AudioEntry item in Index.Audio)
		{
			Count(item.Id, 0, 0, 1, 0);
		}
		foreach (VideoEntry item2 in Index.Video)
		{
			Count(item2.Id, 0, 0, 0, 1);
		}
		Dictionary<string, int> img = new Dictionary<string, int>();
		foreach (ImageEntry image in Index.Images)
		{
			string text = LanguageOf(image.Id);
			if (text != null && o.ContainsKey(text))
			{
				img[text] = img.GetValueOrDefault(text) + 1;
			}
		}
		return (from x in o
			select new GameLanguage(x.Key, x.Value.T, x.Value.P, x.Value.A, x.Value.V, img.GetValueOrDefault(x.Key)) into l
			orderby l.Pages descending, l.Audio descending
			select l).ToList();
		void Count(string aid, int t, int p, int a, int v)
		{
			string text2 = LanguageOf(aid);
			if (text2 != null)
			{
				(int, int, int, int) valueOrDefault = o.GetValueOrDefault(text2);
				o[text2] = (valueOrDefault.Item1 + t, valueOrDefault.Item2 + p, valueOrDefault.Item3 + a, valueOrDefault.Item4 + v);
			}
		}
	}

	public string? TextIn(string aid, string language)
	{
		if (textKeys == null)
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (TextEntry text2 in Index.Texts)
			{
				string text = LanguageOf(text2.Id);
				if (text != null)
				{
					dictionary.TryAdd(LangKey(text2.Id) + "\n" + text, text2.Id);
				}
			}
			textKeys = dictionary;
		}
		return textKeys.GetValueOrDefault(LangKey(aid) + "\n" + language);
	}

	public string TextTarget(string aid)
	{
		string targetLanguage = TargetLanguage;
		if (targetLanguage != null)
		{
			string sourceLanguage = SourceLanguage;
			if (sourceLanguage != null && !(sourceLanguage == targetLanguage) && !(LanguageOf(aid) != sourceLanguage))
			{
				return TextIn(aid, targetLanguage) ?? aid;
			}
		}
		return aid;
	}

	public LearnedLook SaveLearned(BoxLearner.Result r)
	{
		int num = Math.Clamp((int)Math.Round(r.H * 240.0), 24, 200);
		string fill;
		if (!(r.Alpha < 0.98))
		{
			fill = r.Fill;
		}
		else
		{
			string text = ((int)Math.Round(r.Alpha * 255.0)).ToString("X2");
			string fill2 = r.Fill;
			fill = "#" + text + fill2.Substring(1, fill2.Length - 1);
		}
		LearnedLook learnedLook = new LearnedLook(fill, r.Border, r.Text, r.SceneFrom, r.SceneTo, num, Math.Clamp((int)Math.Round((double)num / 22.0), 1, 8), r.X, r.Y, r.W, r.H);
		lock (gate)
		{
			SaveJson(Path.Combine(Dir, "aprendido.json"), learnedLook);
		}
		views = null;
		return learnedLook;
	}

	public void SaveLearnPhotos(IReadOnlyList<BoxLearner.Frame> photos)
	{
		try
		{
			string text = Path.Combine(Dir, "aprendido-fotos");
			if (Directory.Exists(text))
			{
				Directory.Delete(text, recursive: true);
			}
			Directory.CreateDirectory(text);
			for (int i = 0; i < photos.Count; i++)
			{
				File.WriteAllBytes(Path.Combine(text, $"foto-{i + 1:00}.png"), BoxLearner.WritePng(photos[i]));
			}
		}
		catch (IOException)
		{
		}
	}

	public void ForgetLearned()
	{
		try
		{
			File.Delete(Path.Combine(Dir, "aprendido.json"));
		}
		catch (IOException)
		{
		}
		views = null;
	}

	private void SaveDrafts()
	{
		Dictionary<string, List<string>> dictionary = Drafts.Where((KeyValuePair<string, HashSet<string>> k) => k.Value.Count > 0).ToDictionary((KeyValuePair<string, HashSet<string>> k) => k.Key, (KeyValuePair<string, HashSet<string>> k) => k.Value.OrderBy((string x) => x, StringComparer.Ordinal).ToList());
		if (dictionary.Count == 0)
		{
			if (File.Exists(DraftsPath))
			{
				File.Delete(DraftsPath);
			}
		}
		else
		{
			SaveJson(DraftsPath, dictionary);
		}
	}

	public bool IsDraft(string aid, string key)
	{
		lock (gate)
		{
			HashSet<string> value;
			return Drafts.TryGetValue(aid, out value) && value.Contains(key);
		}
	}

	public int DraftsIn(string aid)
	{
		lock (gate)
		{
			HashSet<string> value;
			return Drafts.TryGetValue(aid, out value) ? value.Count : 0;
		}
	}

	public int DraftCount()
	{
		lock (gate)
		{
			return Drafts.Values.Sum((HashSet<string> d) => d.Count);
		}
	}

	public List<string> FilesWithDrafts()
	{
		lock (gate)
		{
			return (from t in Index.Texts
				where Drafts.TryGetValue(t.Id, out HashSet<string> value) && value.Count > 0
				select t.Id).ToList();
		}
	}

	private void ClearDraftLocked(string aid, string key)
	{
		if (Drafts.TryGetValue(aid, out HashSet<string> value) && value.Remove(key))
		{
			if (value.Count == 0)
			{
				Drafts.Remove(aid);
			}
			SaveDrafts();
		}
	}

	public bool SaveDraft(string aid, string key, string text, bool onlyIfEmpty = true)
	{
		lock (gate)
		{
			if (onlyIfEmpty && Texts.TryGetValue(aid, out Dictionary<string, string> value) && value.ContainsKey(key))
			{
				return false;
			}
			if (!Texts.TryGetValue(aid, out Dictionary<string, string> value2))
			{
				value2 = (Texts[aid] = new Dictionary<string, string>());
			}
			value2[key] = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
			SaveJson(Path.Combine(Dir, "texts.json"), Texts);
			if (!Drafts.TryGetValue(aid, out HashSet<string> value3))
			{
				value3 = (Drafts[aid] = new HashSet<string>());
			}
			value3.Add(key);
			SaveDrafts();
		}
		Anchor(aid, key);
		Remember(aid, key);
		Touch();
		return true;
	}

	public List<RefitChange> RefitPlan(string? aid, out int stillNotFit)
	{
		int maxLine = Index.MaxLine;
		int num = 0;
		List<RefitChange> list = new List<RefitChange>();
		foreach (TextEntry text2 in Index.Texts)
		{
			if ((aid != null && text2.Id != aid) || IsDetectedGroup(text2.Group))
			{
				continue;
			}
			bool flag;
			lock (gate)
			{
				flag = Texts.TryGetValue(text2.Id, out Dictionary<string, string> value) && value.Count > 0;
			}
			if (!flag)
			{
				continue;
			}
			try
			{
				foreach (PageInfo item in TextPages(text2.Id))
				{
					if (string.IsNullOrEmpty(item.Translation) || TextFit.Issues(item.Translation, item.Original, maxLine) == 0)
					{
						continue;
					}
					string text = AutoTranslate.Refit(item.Translation, item.Original, maxLine);
					if (text == null)
					{
						num++;
						continue;
					}
					list.Add(new RefitChange(text2.Id, item.Key, item.Translation, text));
					if (TextFit.Issues(text, item.Original, maxLine) != 0)
					{
						num++;
					}
				}
			}
			catch
			{
			}
		}
		stillNotFit = num;
		return list;
	}

	public int SetTexts(IEnumerable<(string File, string Key, string Text)> changes)
	{
		int num = 0;
		lock (gate)
		{
			foreach (var (key, key2, text) in changes)
			{
				if (Texts.TryGetValue(key, out Dictionary<string, string> value) && value.ContainsKey(key2))
				{
					value[key2] = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
					num++;
				}
			}
			if (num > 0)
			{
				SaveJson(Path.Combine(Dir, "texts.json"), Texts);
			}
		}
		if (num > 0)
		{
			Touch();
		}
		return num;
	}

	public void MarkReviewed(string aid, string key)
	{
		lock (gate)
		{
			ClearDraftLocked(aid, key);
		}
		Touch();
	}

	public int MarkAllReviewed(string? aid)
	{
		Dictionary<string, HashSet<string>> marked;
		return MarkAllReviewed(aid, out marked);
	}

	public int MarkAllReviewed(string? aid, out Dictionary<string, HashSet<string>> marked)
	{
		lock (gate)
		{
			marked = Drafts.Where((KeyValuePair<string, HashSet<string>> kv) => aid == null || kv.Key == aid).ToDictionary((KeyValuePair<string, HashSet<string>> kv) => kv.Key, (KeyValuePair<string, HashSet<string>> kv) => new HashSet<string>(kv.Value));
			if (aid == null)
			{
				Drafts.Clear();
			}
			else
			{
				Drafts.Remove(aid);
			}
			if (marked.Count > 0)
			{
				SaveDrafts();
			}
		}
		int num = marked.Values.Sum((HashSet<string> d) => d.Count);
		if (num > 0)
		{
			Touch();
		}
		return num;
	}

	public int UnmarkReviewed(Dictionary<string, HashSet<string>> marked)
	{
		int num = 0;
		lock (gate)
		{
			foreach (var (key, hashSet2) in marked)
			{
				if (!Texts.TryGetValue(key, out Dictionary<string, string> value))
				{
					continue;
				}
				if (!Drafts.TryGetValue(key, out HashSet<string> value2))
				{
					value2 = (Drafts[key] = new HashSet<string>());
				}
				foreach (string item in hashSet2)
				{
					if (value.ContainsKey(item) && value2.Add(item))
					{
						num++;
					}
				}
				if (value2.Count == 0)
				{
					Drafts.Remove(key);
				}
			}
			if (num > 0)
			{
				SaveDrafts();
			}
		}
		if (num > 0)
		{
			Touch();
		}
		return num;
	}

	public void SaveGlossary(List<GlossaryEntry> entries)
	{
		lock (gate)
		{
			glossary = entries;
			SaveJson(GlossaryPath, entries);
		}
		Touch();
	}

	private string? MachineFile(string name)
	{
		lock (gate)
		{
			string path = ((name == "drafts.json") ? DraftsPath : ((name == AnchorFile || name == IdFile) ? Path.Combine(Dir, name) : GlossaryPath));
			return File.Exists(path) ? File.ReadAllText(path) : null;
		}
	}

	public static string RegionNames(uint mask)
	{
		if ((mask & 0x7FFFFFFF) != int.MaxValue && (mask & 0x7F) != 127)
		{
			string text = string.Join(", ", from r in Regions
				where (mask & r.Mask) != 0
				select r.Name);
			if (text == null || text.Length <= 0)
			{
				return "ninguna";
			}
			return text;
		}
		return Tr.T("todas las regiones");
	}

	private void ApplyRegion(Smdh s)
	{
		uint? regionMaskToWrite = RegionMaskToWrite;
		if (regionMaskToWrite.HasValue)
		{
			uint valueOrDefault = regionMaskToWrite.GetValueOrDefault();
			s.RegionLock = valueOrDefault;
		}
	}

	public string? WriteLocale(string root, string titleId)
	{
		if (Locale.Length == 0)
		{
			return null;
		}
		string text = Path.Combine(root, "luma", "titles", titleId);
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, "locale.txt");
		File.WriteAllText(text2, Locale, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		return text2;
	}

	public string? WriteLocaleExtra(string gamePath)
	{
		if (Locale.Length == 0)
		{
			return null;
		}
		string text = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(gamePath)), Path.GetFileNameWithoutExtension(gamePath) + " - región Luma");
		if (Directory.Exists(text))
		{
			Directory.Delete(text, recursive: true);
		}
		WriteLocale(text, TitleId);
		return text;
	}

	private static string SafeId(string id)
	{
		return Regex.Replace(id, "[^a-zA-Z0-9_.-]+", "_");
	}

	private string SubsPath(string videoId)
	{
		return Path.Combine(SubsDir, SafeId(videoId) + ".json");
	}

	public SubtitleTrack? GetSubtitles(string videoId)
	{
		string path = SubsPath(videoId);
		lock (gate)
		{
			return File.Exists(path) ? JsonSerializer.Deserialize<SubtitleTrack>(File.ReadAllText(path), Json) : null;
		}
	}

	public bool HasSubtitles(string videoId)
	{
		SubtitleTrack? subtitles = GetSubtitles(videoId);
		if (subtitles == null)
		{
			return false;
		}
		return subtitles.Lines.Count > 0;
	}

	public void SaveSubtitles(string videoId, SubtitleTrack track)
	{
		lock (gate)
		{
			string path = SubsPath(videoId);
			if (track.Lines.Count == 0 && track.Audio == null)
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
			else
			{
				Directory.CreateDirectory(SubsDir);
				AtomicWrite(path, JsonSerializer.Serialize(track, Json));
			}
		}
		Touch();
		BurnSoon(videoId);
	}

	private void BurnSoon(string videoId)
	{
		if (!AutoBurn)
		{
			return;
		}
		lock (burnTimers)
		{
			if (burnTimers.TryGetValue(videoId, out Timer value))
			{
				value.Change(AutoBurnDelay, Timeout.InfiniteTimeSpan);
				return;
			}
			burnTimers[videoId] = new Timer((object? _) =>
			{
				lock (burnTimers)
				{
					if (burnTimers.Remove(videoId, out Timer value2))
					{
						value2.Dispose();
					}
				}
				_ = BurnInBackground(videoId);
			}, null, AutoBurnDelay, Timeout.InfiniteTimeSpan);
		}
	}

	public string? SubtitleFile(string videoId, string ext = ".ass")
	{
		SubtitleTrack subtitles = GetSubtitles(videoId);
		if (subtitles == null || subtitles.Lines.Count == 0)
		{
			return null;
		}
		string text = Path.Combine(Path.GetTempPath(), "turnabout_subs");
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, SafeId(videoId) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ext);
		Subtitles.Write(subtitles, text2, StyleFor(subtitles));
		return text2;
	}

	private string? SubtitlesStamp(string videoId)
	{
		SubtitleTrack subtitles = GetSubtitles(videoId);
		if (subtitles == null || subtitles.Lines.Count == 0)
		{
			return null;
		}
		string s = JsonSerializer.Serialize(subtitles.Lines.Select((SubLine l) => new { l.Start, l.End, l.Original, l.Text }), Json) + JsonSerializer.Serialize(StyleFor(subtitles), Json);
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 16);
	}

	private void MarkSubtitlesBurned(string videoId, string? stamp)
	{
		lock (gate)
		{
			JsonObject jsonObject = (Meta["subs_burned"] as JsonObject) ?? new JsonObject();
			jsonObject[videoId] = stamp;
			Meta["subs_burned"] = jsonObject;
			SaveMeta();
		}
	}

	public List<VideoEntry> ScenesToBurn()
	{
		return Index?.Video.Where((VideoEntry v) => SubtitlesStamp(v.Id) != null && !BurnReady(v.Id)).ToList() ?? new List<VideoEntry>();
	}

	public List<string> BurnPendingSubtitles(Progress? p = null)
	{
		List<string> problems = new List<string>();
		List<VideoEntry> todo = ScenesToBurn();
		double total = Math.Max(1E-06, todo.Sum((VideoEntry v) => Math.Max(1.0, v.Seconds)));
		double[] done = new double[todo.Count];
		Stopwatch clock = Stopwatch.StartNew();
		object report = new object();
		double shown = 0.0;
		Parallel.For(0, todo.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = 1
		}, (int i) =>
		{
			VideoEntry v = todo[i];
			double share = Math.Max(1.0, v.Seconds) / total;
			Step(0.0, Tr.T("esperando…"));
			try
			{
				BurnScene(v, Step, background: false);
			}
			catch (Exception ex)
			{
				lock (problems)
				{
					problems.Add(v.Name + ": " + ex.Message);
				}
			}
			Step(1.0, "lista");
			void Step(double f, string what)
			{
				lock (report)
				{
					done[i] = Math.Max(done[i], share * Math.Clamp(f, 0.0, 1.0));
					shown = Math.Max(shown, Math.Min(1.0, done.Sum()));
					p?.Invoke(shown, Tr.F("Escena {0} de {1} ({2}): {3}{4}", i + 1, todo.Count, v.Name, what, TimeLeft(clock.Elapsed.TotalSeconds, shown)));
				}
			}
		});
		p?.Invoke(1.0, "Listo");
		return problems;
	}

	private static string TimeLeft(double spent, double done)
	{
		if (done < 0.03 || spent < 3.0)
		{
			return "";
		}
		double num = spent * (1.0 - done) / done;
		if (num < 60.0)
		{
			return Tr.F(" · quedan ~{0:0} s", Math.Max(5.0, Math.Round(num / 5.0) * 5.0));
		}
		return Tr.F(" · quedan ~{0:0} min", Math.Ceiling(num / 60.0));
	}

	public double? BurnProgress(string videoId)
	{
		lock (burning)
		{
			double value;
			return burning.TryGetValue(videoId, out value) ? new double?(value) : ((double?)null);
		}
	}

	public bool BurnReady(string videoId)
	{
		string text = SubtitlesStamp(videoId);
		if (text != null && VideoModified(videoId))
		{
			return (string?)Meta["subs_burned"]?[videoId] == text;
		}
		return false;
	}

	public string? BurnProblem(string videoId)
	{
		lock (burning)
		{
			return burnProblems.GetValueOrDefault(videoId);
		}
	}

	private void BurnScene(VideoEntry v, Action<double, string> step, bool background)
	{
		SemaphoreSlim value;
		lock (sceneLocks)
		{
			if (!sceneLocks.TryGetValue(v.Id, out value))
			{
				value = (sceneLocks[v.Id] = new SemaphoreSlim(1));
			}
		}
		value.Wait();
		try
		{
			if (BurnReady(v.Id))
			{
				step(1.0, Tr.T("ya estaba lista"));
				return;
			}
			string text = SubtitleFile(v.Id);
			if (text == null)
			{
				return;
			}
			try
			{
				SubtitleVideoInGame(v.Id, text, (double x, string what) =>
				{
					step(x, what);
				}, background);
			}
			finally
			{
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
			}
		}
		finally
		{
			value.Release();
		}
	}

	public Task BurnInBackground(string videoId)
	{
		VideoEntry v = Index?.Video.FirstOrDefault((VideoEntry x) => x.Id == videoId);
		if (v == null || SubtitlesStamp(videoId) == null || BurnReady(videoId) || Video.FindMobipeg() == null || Video.FindSubtitleFfmpeg() == null)
		{
			return Task.CompletedTask;
		}
		lock (burning)
		{
			if (burning.ContainsKey(videoId))
			{
				return Task.CompletedTask;
			}
			burning[videoId] = 0.0;
			burnProblems.Remove(videoId);
		}
		BurnChanged?.Invoke(videoId);
		return Task.Run(() =>
		{
			try
			{
				double last = -1.0;
				BurnScene(v, (double f, string _) =>
				{
					lock (burning)
					{
						burning[videoId] = f;
					}
					if (f - last >= 0.02 || f >= 1.0)
					{
						last = f;
						BurnChanged?.Invoke(videoId);
					}
				}, background: true);
			}
			catch (Exception ex)
			{
				lock (burning)
				{
					burnProblems[videoId] = ex.Message;
				}
			}
			finally
			{
				lock (burning)
				{
					burning.Remove(videoId);
				}
				BurnChanged?.Invoke(videoId);
			}
			if (!BurnReady(videoId) && BurnProblem(videoId) == null)
			{
				BurnInBackground(videoId);
			}
		});
	}

	public byte[]? StereoPreview(string videoId, SubtitleStyle style)
	{
		SubtitleTrack subtitles = GetSubtitles(videoId);
		if (subtitles == null || subtitles.Lines.Count == 0 || !Video.Is3D(VideoPath(videoId)))
		{
			return null;
		}
		SubLine subLine = subtitles.Lines.FirstOrDefault((SubLine l) => l.Text.Trim().Length > 0) ?? subtitles.Lines[0];
		string text = Path.Combine(Path.GetTempPath(), "turnabout_subs");
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, SafeId(videoId) + "_3d_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".ass");
		try
		{
			Subtitles.Write(subtitles, text2, style);
			return Video.StereoPreview(VideoPath(videoId), text2, style.StereoDepth, (subLine.Start + subLine.End) / 2.0);
		}
		finally
		{
			try
			{
				File.Delete(text2);
			}
			catch
			{
			}
		}
	}

	public SubtitleStyle StyleFor(SubtitleTrack? t)
	{
		return t?.Style ?? SubtitleStyle;
	}

	public void SetSceneRecording(string videoId, byte[] wav)
	{
		Wav.Read(wav);
		Directory.CreateDirectory(SubsDir);
		string text = SafeId(videoId) + ".wav";
		File.WriteAllBytes(Path.Combine(SubsDir, text), wav);
		SubtitleTrack subtitleTrack = GetSubtitles(videoId) ?? new SubtitleTrack();
		subtitleTrack.Audio = text;
		SaveSubtitles(videoId, subtitleTrack);
	}

	public List<AudioEntry> TracksOf(VideoEntry v)
	{
		return Index.Audio.Where((AudioEntry a) => a.Id.StartsWith(v.Id + "|", StringComparison.Ordinal)).ToList();
	}

	public string? SceneAudioId(VideoEntry v)
	{
		string chosen = (string?)Meta["scene_audio"]?[v.Id];
		if (chosen == null || !Index.Audio.Any((AudioEntry a) => a.Id == chosen))
		{
			return v.AudioId;
		}
		return chosen;
	}

	public void SetSceneAudio(string videoId, string? audioId)
	{
		JsonObject jsonObject = (Meta["scene_audio"] as JsonObject) ?? new JsonObject();
		if (audioId == null)
		{
			jsonObject.Remove(videoId);
		}
		else
		{
			jsonObject[videoId] = audioId;
		}
		Meta["scene_audio"] = jsonObject;
		SaveMeta();
		Touch();
	}

	public string AudioFile(string aid)
	{
		return AudioPath(aid);
	}

	public string? SceneRecording(string videoId)
	{
		string text = GetSubtitles(videoId)?.Audio;
		string text2 = ((text == null) ? null : Path.Combine(SubsDir, Path.GetFileName(text)));
		if (text2 == null || !File.Exists(text2))
		{
			return null;
		}
		return text2;
	}

	public void RemoveSceneRecording(string videoId)
	{
		string text = SceneRecording(videoId);
		if (text != null)
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
		SubtitleTrack subtitles = GetSubtitles(videoId);
		if (subtitles != null)
		{
			subtitles.Audio = null;
			SaveSubtitles(videoId, subtitles);
		}
	}

	public byte[]? SceneAudioWav(VideoEntry v, bool recording = true, bool full = false)
	{
		string text = (recording ? SceneRecording(v.Id) : null);
		if (text != null)
		{
			return File.ReadAllBytes(text);
		}
		string text2 = SceneVoiceId(v);
		if (text2 != null)
		{
			return Mix(AudioWav(v.AudioId), AudioWav(text2));
		}
		string text3 = SceneAudioId(v);
		if (text3 != null)
		{
			return AudioWav(text3);
		}
		string text4 = VideoPath(v.Id);
		try
		{
			if (Video.HasEmbeddedAudio(text4))
			{
				return MoflexAudio.DecodeWav(text4);
			}
		}
		catch
		{
			return null;
		}
		if (Video.AudioCodec(text4) < 0)
		{
			return null;
		}
		string text5 = Video.FindFfmpeg();
		if (text5 == null)
		{
			return null;
		}
		List<string> list = new List<string>();
		list.Add("-v");
		list.Add("error");
		list.Add("-i");
		list.Add(text4);
		list.Add("-vn");
		list.Add("-map");
		list.Add("0:a:0");
		list.AddRange(full ? Array.Empty<string>() : new string[4] { "-ac", "1", "-ar", "16000" });
		list.Add("-f");
		list.Add("wav");
		list.Add("-");
		var (num, array, _) = Video.Run(text5, new List<string>(list));
		if (num != 0 || array.Length <= 1000)
		{
			return null;
		}
		return array;
	}

	public string? SceneVoiceId(VideoEntry v)
	{
		if (v.VoiceId == null || SceneAudioChosen(v) || !(SceneAudioId(v) == v.AudioId) || !Index.Audio.Any((AudioEntry a) => a.Id == v.VoiceId))
		{
			return null;
		}
		return v.VoiceId;
	}

	private static byte[] Mix(byte[] a, byte[] b)
	{
		(float[][] Channels, int Rate) tuple = Wav.Read(a);
		float[][] item = tuple.Channels;
		int item2 = tuple.Rate;
		(float[][] Channels, int Rate) tuple2 = Wav.Read(b);
		float[][] item3 = tuple2.Channels;
		int item4 = tuple2.Rate;
		short[][] array = Wav.Convert(item, item2, item.Length, item2);
		short[][] array2 = Wav.Convert(item3, item4, item.Length, item2);
		int num = Math.Max(array[0].Length, array2[0].Length);
		short[][] array3 = new short[array.Length][];
		for (int i = 0; i < array.Length; i++)
		{
			array3[i] = new short[num];
			for (int j = 0; j < num; j++)
			{
				array3[i][j] = (short)Math.Clamp(((j < array[i].Length) ? array[i][j] : 0) + ((j < array2[i].Length) ? array2[i][j] : 0), -32768, 32767);
			}
		}
		return Wav.Write(array3, item2);
	}

	public bool SceneAudioChosen(VideoEntry v)
	{
		string c = (string?)Meta["scene_audio"]?[v.Id];
		if (c != null && c != v.AudioId)
		{
			return Index.Audio.Any((AudioEntry a) => a.Id == c);
		}
		return false;
	}

	public string? SceneAudioSource(VideoEntry v)
	{
		string text = SceneAudioId(v);
		if (text == null)
		{
			if (!SceneHasSound(v))
			{
				return null;
			}
			return Tr.T("dentro del vídeo");
		}
		if (text.StartsWith(v.Id + "|", StringComparison.Ordinal))
		{
			return Tr.T("dentro del vídeo");
		}
		string[] array = text.Split('|');
		string text2 = array[^1].Split('/')[^1];
		string text3 = SceneVoiceId(v);
		if (text3 != null)
		{
			text2 = text2 + " + " + text3.Split('|')[^1].Split('/')[^1];
		}
		if (array.Length <= 1)
		{
			return Tr.T("archivo ") + text2;
		}
		return Tr.F("archivo {0} (en {1})", text2, array[0].Split('/')[^1]);
	}

	public static string SilentText(VideoEntry v)
	{
		if (!v.SoundMissing)
		{
			return Tr.T("Sin sonido (el vídeo no tiene audio)");
		}
		return Tr.T("Sin sonido: no se encontró su audio");
	}

	public bool SceneHasSound(VideoEntry v)
	{
		bool flag = SceneAudioId(v) != null;
		if (!flag)
		{
			int num = Video.AudioCodec(VideoPath(v.Id));
			bool flag2 = (((uint)num <= 2u || num == 4) ? true : false);
			flag = flag2;
		}
		return flag;
	}
}
