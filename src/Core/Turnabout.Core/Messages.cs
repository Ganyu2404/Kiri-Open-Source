// Looks at a file and picks the right text reader for it.
using System;

namespace Turnabout.Core;

public static class Messages
{
	public static bool Looks(ReadOnlySpan<byte> d)
	{
		if (Scmf.Is(d) || LuaStrings.Is(d))
		{
			return true;
		}
		if ((d.Length < 4 || d[0] != 71 || d[1] != 77 || d[2] != 68 || d[3] != 0) && !Msbt.Is(d) && !Xscr.Is(d) && !FeMessages.Is(d) && !PokeText.Is(d) && !T2b.Is(d) && !Gmsg.Is(d) && !Qm.Is(d) && !Mbm.Is(d) && !DqMsg.Is(d) && !AtlusMsg.Is(d) && !Papa.Is(d) && !Bmg.Is(d) && !Mdt.Is(d) && !Jmsg.Is(d) && !Lmd.Is(d) && !Smas.Is(d) && !Fmg.Is(d) && !Btxt.Is(d) && !Mes.Is(d) && !SharpMsg.Is(d) && !Gmml.Is(d) && !TriAceDmr.Is(d))
		{
			return DqFpt.Is(d) || ZMsgPack.Is(d) || Rules.RuleEngine.Matches(d);
		}
		return true;
	}

	public static IMessages Open(byte[] d)
	{
		if (Scmf.Is(d))
		{
			return new Scmf(d);
		}
		if (LuaStrings.Is(d))
		{
			return new LuaStrings(d);
		}
		if (ZMsgPack.Is(d))
		{
			return new ZMsgPack(d);
		}
		if (!TriAceDmr.Is(d))
		{
			if (!DqFpt.Is(d))
			{
				if (!Bmg.Is(d))
				{
					if (!Mdt.Is(d))
					{
						if (!Jmsg.Is(d))
						{
							if (!Lmd.Is(d))
							{
								if (!Smas.Is(d))
								{
									if (!Fmg.Is(d))
									{
										if (!Btxt.Is(d))
										{
											if (!Mes.Is(d))
											{
												if (!SharpMsg.Is(d))
												{
													if (!Gmml.Is(d))
													{
														if (!Papa.Is(d))
														{
															if (!Msbt.Is(d))
															{
																if (!Xscr.Is(d))
																{
																	if (!FeMessages.Is(d))
																	{
																		if (!PokeText.Is(d))
																		{
																			if (!T2b.Is(d))
																			{
																				if (!Gmsg.Is(d))
																				{
																					if (!Qm.Is(d))
																					{
																						if (!Mbm.Is(d))
																						{
																							if (!DqMsg.Is(d))
																							{
																								if (!AtlusMsg.Is(d))
																								{
																									if (!AtlusTbl.Is(d))
																									{
																										return Rules.RuleEngine.TryOpen(d) ?? new Gmd(d);
																									}
																									return new AtlusTbl(d);
																								}
																								return new AtlusMsg(d);
																							}
																							return new DqMsg(d);
																						}
																						return new Mbm(d);
																					}
																					return new Qm(d);
																				}
																				return new Gmsg(d);
																			}
																			return new T2b(d);
																		}
																		return new PokeText(d);
																	}
																	return new FeMessages(d);
																}
																return new Xscr(d);
															}
															return new Msbt(d);
														}
														return new Papa(d);
													}
													return new Gmml(d);
												}
												return new SharpMsg(d);
											}
											return new Mes(d);
										}
										return new Btxt(d);
									}
									return new Fmg(d);
								}
								return new Smas(d);
							}
							return new Lmd(d);
						}
						return new Jmsg(d);
					}
					return new Mdt(d);
				}
				return new Bmg(d);
			}
			return new DqFpt(d);
		}
		return new TriAceDmr(d);
	}
}
