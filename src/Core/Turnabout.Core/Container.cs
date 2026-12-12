// The common idea of "a file with files inside", and how to tell which kind it is.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public abstract class Container
{
	public abstract IReadOnlyList<string> Paths { get; }

	public virtual string Kind => GetType().Name;

	public abstract byte[] Get(string path);

	public abstract void Set(string path, byte[] data);

	public abstract byte[] Build();

	public static Container? Open(byte[] data)
	{
		if (data.Length < 16)
		{
			return null;
		}
		if (data[0] == 65 && data[1] == 82 && data[2] == 67 && data[3] == 0)
		{
			return new ArcContainer(new Arc(data));
		}
		if (Sarc.Is(data))
		{
			return new SarcContainer(new Sarc(data));
		}
		if (Narc.Is(data))
		{
			return new NarcContainer(new Narc(data));
		}
		if (Ctpk.Is(data))
		{
			return new CtpkContainer(new Ctpk(data));
		}
		if (Xfsa.Is(data))
		{
			return new XfsaContainer(new Xfsa(data));
		}
		if (Xpck.Is(data))
		{
			return new XpckContainer(new Xpck(data));
		}
		if (Csar.Is(data))
		{
			return new CsarContainer(data);
		}
		if (Darc.Is(data))
		{
			return new DarcContainer(new Darc(data));
		}
		if (Arc0.Is(data))
		{
			return new Arc0Container(new Arc0(data));
		}
		if (GrezzoArc.Is(data))
		{
			return new GrezzoContainer(new GrezzoArc(data));
		}
		if (AtlusPack.Is(data))
		{
			return new AtlusContainer(new AtlusPack(data));
		}
		if (Xbb.Is(data))
		{
			return new XbbContainer(new Xbb(data));
		}
		if (Arcv.Is(data))
		{
			return new SimpleContainer(new Arcv(data), "arcv");
		}
		if (B123.Is(data))
		{
			return new SimpleContainer(new B123(data), "b123");
		}
		if (Zdp.Is(data))
		{
			return new SimpleContainer(new Zdp(data), "zdp");
		}
		if (Spc.Is(data))
		{
			return new SimpleContainer(new Spc(data), "spc");
		}
		if (NonaryMain.Is(data))
		{
			return new SimpleContainer(new NonaryMain(data), "nonary");
		}
		if (SePack.Is(data))
		{
			return new SimpleContainer(new SePack(data), "se-pack");
		}
		if (KonamiPack.Is(data))
		{
			return new SimpleContainer(new KonamiPack(data), "konami-pack");
		}
		if (Bfp.Is(data))
		{
			return new SimpleContainer(new Bfp(data), "bfp");
		}
		if (StingPck.Is(data))
		{
			return new SimpleContainer(new StingPck(data), "sting-pck");
		}
		if (Fab.IsBundle(data) || Fab.IsTexture(data))
		{
			return new FabContainer(new Fab(data));
		}
		if (Dgkp.Is(data))
		{
			return new SimpleContainer(new Dgkp(data), "dgkp");
		}
		if (Fpac.Is(data))
		{
			return new SimpleContainer(new Fpac(data), "fpac");
		}
		if (Tarc.Is(data))
		{
			return new SimpleContainer(new Tarc(data), "tarc");
		}
		if (TriAcePack.Is(data))
		{
			return new SimpleContainer(new TriAcePack(data), "triace-pack");
		}
		if (Mpak.Is(data))
		{
			return new SimpleContainer(new Mpak(data), "mpak");
		}
		if (CwarArchive.Is(data))
		{
			CwarArchive cwarArchive = new CwarArchive(data);
			if (cwarArchive.Names.Count <= 0)
			{
				return null;
			}
			return new SimpleContainer(cwarArchive, "bcwar");
		}
		if (Cdar.Is(data))
		{
			return new SimpleContainer(new Cdar(data), "cdar");
		}
		if (X3.Is(data))
		{
			return new SimpleContainer(new X3(data), "x3");
		}
		if (G1t.Is(data))
		{
			G1t g1t = new G1t(data);
			if (g1t.Entries.Count <= 0)
			{
				return null;
			}
			return new G1tContainer(g1t);
		}
		if (Lz3ds.Is(data))
		{
			return new SimpleContainer(new Lz3ds(data), "3ds-lz");
		}
		if (Amb.Is(data))
		{
			return new SimpleContainer(new Amb(data), "amb");
		}
		if (Apk.Is(data))
		{
			return new SimpleContainer(new Apk(data), "apk");
		}
		if (Jarc.Is(data))
		{
			return new SimpleContainer(new Jarc(data), "jarc");
		}
		if (Totx.Is(data))
		{
			return new SimpleContainer(new Totx(data), "totx");
		}
		if (Cgrp.Is(data))
		{
			return new SimpleContainer(new Cgrp(data), "cgrp");
		}
		if (PcSb.Is(data))
		{
			return new SimpleContainer(new PcSb(data), "pc-sb");
		}
		if (U8.Is(data))
		{
			return new SimpleContainer(new U8(data), "u8");
		}
		if (Mtxt.Is(data))
		{
			return new SimpleContainer(new Mtxt(data), "mtxt");
		}
		if (Spr3.Is(data))
		{
			return new SimpleContainer(new Spr3(data), "spr3");
		}
		if (Ztex.Is(data))
		{
			Ztex ztex = new Ztex(data);
			if (ztex.Entries.Count <= 0)
			{
				return null;
			}
			return new ZtexContainer(ztex);
		}
		if (Stex.Is(data))
		{
			Stex stex = Stex.TryOpen(data);
			if (stex == null)
			{
				return null;
			}
			return new StexContainer(stex);
		}
		if (Ctxb.Is(data))
		{
			Ctxb ctxb = new Ctxb(data);
			if (ctxb.Entries.Count <= 0)
			{
				return null;
			}
			return new CtxbContainer(ctxb);
		}
		if (Garc.Is(data))
		{
			return new GarcContainer(new Garc(data));
		}
		if (Cgfx.Is(data))
		{
			Cgfx cgfx = new Cgfx(data);
			if (cgfx.Entries.Count <= 0)
			{
				return null;
			}
			return new CgfxContainer(cgfx);
		}
		if (Bch.Is(data))
		{
			Bch bch = new Bch(data);
			if (bch.Entries.Count <= 0)
			{
				return null;
			}
			return new BchContainer(bch);
		}
		if (Yaz0.Is(data))
		{
			Container container = Open(Yaz0.Decompress(data));
			if (container != null)
			{
				return new Yaz0Container(container, data.AsSpan(8, 8).ToArray());
			}
			return null;
		}
		if (data[0] == 0x40 && AcbContainer.Is(data))
		{
			return new AcbContainer(data);
		}
		return null;
	}

	private static bool NewMagic(ReadOnlySpan<byte> d)
	{
		if (!d.StartsWith("ARCV"u8) && !d.StartsWith("B123"u8) && !d.StartsWith("datapack"u8) && !d.StartsWith("CPS."u8) && !d.StartsWith("ztex"u8) && !d.StartsWith("PACK"u8) && !d.StartsWith("PACA"u8) && (d.Length < 12 || !d.Slice(8, 4).SequenceEqual("SPR3"u8)) && BinaryPrimitives.ReadUInt32LittleEndian(d) != 3621168824u && !d.StartsWith("RTFP"u8) && !d.StartsWith("Filename"u8) && !d.StartsWith("FBRC"u8) && !d.StartsWith("DGKP"u8) && !d.StartsWith("FPAC"u8) && !d.StartsWith("TBAF"u8) && !d.StartsWith("P@CK"u8) && !d.StartsWith("mpak"u8))
		{
			return Cwar.Is(d);
		}
		return true;
	}

	public static bool Named(string id)
	{
		string text = Path.GetExtension(id.Split('|')[^1]).ToLowerInvariant();
		if (text != null)
		{
			int length = text.Length;
			if (length == 0)
			{
				goto IL_00d7;
			}
			if (length == 4)
			{
				switch (text[1])
				{
				case 'p':
					break;
				case 'd':
					goto IL_0081;
				case 'b':
					goto IL_009d;
				case 'f':
					goto IL_00ac;
				case 'v':
					goto IL_00bb;
				case 'e':
					goto IL_00ca;
				default:
					goto IL_00db;
				}
				if (text == ".pck" || text == ".pkg")
				{
					goto IL_00d7;
				}
			}
		}
		goto IL_00db;
		IL_00ac:
		if (text == ".fnt")
		{
			goto IL_00d7;
		}
		goto IL_00db;
		IL_00bb:
		if (text == ".vap")
		{
			goto IL_00d7;
		}
		goto IL_00db;
		IL_00d7:
		return true;
		IL_009d:
		if (text == ".bin")
		{
			goto IL_00d7;
		}
		goto IL_00db;
		IL_0081:
		if (text == ".dat" || text == ".dpk")
		{
			goto IL_00d7;
		}
		goto IL_00db;
		IL_00db:
		return false;
		IL_00ca:
		if (text == ".enc")
		{
			goto IL_00d7;
		}
		goto IL_00db;
	}

	public static Container? OpenNamed(string id, byte[] data)
	{
		Container container = Open(data);
		if (container != null)
		{
			return container;
		}
		if (!Named(id))
		{
			return null;
		}
		int num;
		switch (Path.GetExtension(id.Split('|')[^1]).ToLowerInvariant())
		{
		case ".pck":
			if (L5Pck.Is(data))
			{
				return new SimpleContainer(new L5Pck(data), "l5-pck");
			}
			if (BnTable.Is(data))
			{
				return new SimpleContainer(new BnTable(data), "bn-table");
			}
			break;
		case ".pkg":
			if (MsPkg.Is(data))
			{
				return new SimpleContainer(new MsPkg(data), "pkg");
			}
			break;
		case ".dat":
			if (DqDat.Is(data))
			{
				return new SimpleContainer(new DqDat(data), "dq-dat");
			}
			if (BnTable.Is(data))
			{
				return new SimpleContainer(new BnTable(data), "bn-table");
			}
			if (IntiDat.Is(data))
			{
				return new SimpleContainer(new IntiDat(data), "inti-dat");
			}
			break;
		case ".dpk":
			if (Dpk.Is(data))
			{
				return new SimpleContainer(new Dpk(data), "dpk");
			}
			break;
		case ".bin":
			if (FlBin.Is(data))
			{
				return new SimpleContainer(new FlBin(data), "fl-bin");
			}
			if (Skb.Is(data))
			{
				return new SimpleContainer(new Skb(data), "skb");
			}
			if (Nlp.Is(data))
			{
				return new SimpleContainer(new Nlp(data), "nlp");
			}
			num = 8;
			goto IL_022b;
		case ".vap":
			num = 11;
			goto IL_022b;
		case ".fnt":
			if (IntiTable.Is(data, vap: false))
			{
				return new SimpleContainer(new IntiTable(data, vap: false), "inti-fnt");
			}
			break;
		case ".enc":
			if (Enc.Is(data))
			{
				return new SimpleContainer(new Enc(data), "enc");
			}
			break;
		case "":
			{
				if (CattlePack.Is(data))
				{
					return new SimpleContainer(new CattlePack(data), "cattle-pack");
				}
				break;
			}
			IL_022b:
			if (!IntiTable.Is(data, vap: true))
			{
				if (num == 8)
				{
					if (NamcoBin.Is(data))
					{
						return new SimpleContainer(new NamcoBin(data), "namco-bin");
					}
					if (SangoBin.Is(data))
					{
						return new SimpleContainer(new SangoBin(data), "sango-bin");
					}
					break;
				}
				if (num == 11)
				{
					break;
				}
			}
			return new SimpleContainer(new IntiTable(data, vap: true), "vap");
		}
		return null;
	}

	public static bool Looks(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16)
		{
			if ((d[0] != 65 || d[1] != 82 || d[2] != 67 || d[3] != 0) && !Sarc.Is(d) && !Narc.Is(d) && !Ctpk.Is(d) && !Yaz0.Is(d) && !Xfsa.Is(d) && !Xpck.Is(d) && !Csar.Is(d) && !Darc.Is(d) && !Garc.Is(d) && !Cgfx.Is(d) && !Bch.Is(d) && !Arc0.Is(d) && !GrezzoArc.Is(d) && !Ctxb.Is(d) && !AtlusPack.Is(d) && !Stex.Is(d) && !Xbb.Is(d) && !d.StartsWith("@UTF"u8))
			{
				return NewMagic(d);
			}
			return true;
		}
		return false;
	}
}
