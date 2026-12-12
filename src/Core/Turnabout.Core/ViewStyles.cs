// The ready-made preview looks.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class ViewStyles
{
	public static readonly ViewStyle Ace = new ViewStyle(Tr.T("Diálogo"), Tr.T("Cuadro de diálogo de Ace Attorney"), "#6B4C3A", "#1D1512", Floor: true, "#E00A1428", "#E6FFFFFF", 80, 2, NameTag: false, Centered: false);

	private static readonly ViewStyle[] Kanata = new ViewStyle[3]
	{
		new ViewStyle(Tr.T("Diálogo"), Tr.T("Caja roja de la pantalla de arriba, con la etiqueta del nombre a la izquierda (2 líneas)"), "#4A3426", "#150F0C", Floor: false, "#7A0000", "#E8E0D0", 64, 2, NameTag: true, Centered: false),
		new ViewStyle(Tr.T("Menú"), Tr.T("Menús y botones: pantalla negra y botones verde oliva con una línea"), "#050505", "#101010", Floor: false, "#6B7360", "#D8D8D8", 46, 1, NameTag: false, Centered: true),
		new ViewStyle("Ayuda", Tr.T("Cuadro rojo grande de tutoriales y explicaciones (muchas líneas)"), "#2A2018", "#0E0A08", Floor: false, "#7A0000", "#E8E0D0", 190, 9, NameTag: false, Centered: false)
	};

	private static readonly ViewStyle[] FireEmblem = new ViewStyle[3]
	{
		new ViewStyle(Tr.T("Conversación"), Tr.T("Escenas con retratos: caja de pergamino abajo con el nombre del personaje en una pestaña oscura encima (2 líneas)"), "#4B2F6B", "#150C26", Floor: false, "#F3E2BC", "#9A7B4A", 62, 2, NameTag: true, Centered: false, "#3B2A16", TagOnTop: true),
		new ViewStyle("Etiqueta", Tr.T("Nombres y opciones de los menús: una línea sobre pergamino, sobre el damasco azul de la pantalla de abajo"), "#1F4656", "#0C222C", Floor: false, "#F3E2BC", "#9A7B4A", 38, 1, NameTag: false, Centered: false, "#3B2A16"),
		new ViewStyle(Tr.T("Descripción"), Tr.T("Tutoriales y descripciones: panel de pergamino con varias líneas en la pantalla de abajo"), "#1F4656", "#0C222C", Floor: false, "#F3E2BC", "#9A7B4A", 100, 4, NameTag: false, Centered: false, "#3B2A16")
	};

	private static readonly ViewStyle[] DragonQuest = new ViewStyle[4]
	{
		new ViewStyle(Tr.T("Conversación"), Tr.T("Caja gris oscura con borde blanco y el nombre en una pestaña encima. El juego parte las líneas solo y, si el texto es largo, lo desplaza (flecha ▼): no hay límite"), "#7A7766", "#2A2822", Floor: false, "#D0343437", "#F2F2F2", 90, 4, NameTag: true, Centered: false, "#FFFFFF", TagOnTop: true, AutoWrap: true),
		new ViewStyle("Etiqueta", Tr.T("Opciones y nombres de los menús: una línea en caja oscura"), "#7A7766", "#2A2822", Floor: false, "#D0343437", "#F2F2F2", 40, 1, NameTag: false, Centered: false),
		new ViewStyle(Tr.T("Descripción"), Tr.T("Textos largos de menús y ayudas (varias líneas)"), "#7A7766", "#2A2822", Floor: false, "#D0343437", "#F2F2F2", 110, 5, NameTag: false, Centered: false, "#FFFFFF", TagOnTop: false, AutoWrap: true),
		new ViewStyle("Aldeano", Tr.T("Habitantes y carteles (texto que empieza por «*:»): la misma caja pero sin pestaña de nombre, unas 3 líneas; el juego parte y desplaza el texto"), "#7A7766", "#2A2822", Floor: false, "#D0343437", "#F2F2F2", 70, 3, NameTag: false, Centered: false, "#FFFFFF", TagOnTop: false, AutoWrap: true)
	};

	public static IReadOnlyList<ViewStyle> For(string titleId, string game = "")
	{
		if (!(titleId == "0004000000065C00"))
		{
			if (!game.StartsWith("Fire Emblem", StringComparison.OrdinalIgnoreCase))
			{
				if (!(titleId == "000400000018F000") && !game.StartsWith("DRAGON QUEST VII", StringComparison.OrdinalIgnoreCase))
				{
					return new ViewStyle[1] { Ace };
				}
				return DragonQuest;
			}
			return FireEmblem;
		}
		return Kanata;
	}

	public static int ByShape(string original)
	{
		string text = Regex.Replace(original, "<[^<>]*>", "").Replace("\r\n", "\n");
		if (text.StartsWith("*:", StringComparison.Ordinal))
		{
			return 3;
		}
		if (text.Split('\n').Length <= 1 && text.Trim().Length <= 28)
		{
			return 1;
		}
		if (text.Length >= 300 || original.Contains("<$Wm", StringComparison.Ordinal))
		{
			return 0;
		}
		return 2;
	}
}
