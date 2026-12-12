// The letter style you picked to make new letters.
namespace Turnabout.Core;

public sealed record FontChoice(string Family, string? File, double Size, bool Bold, bool Italic, int Spacing)
{
	public int CellH { get; init; }

	public string Label => Tr.F("{0} {1:0.#} px{2}{3}{4}", Family, Size, (Bold ? Tr.T(" negrita") : ""), (Italic ? Tr.T(" cursiva") : ""), ((Spacing != 0) ? Tr.F(", espaciado {0:+0;-0}", Spacing) : ""));
}
