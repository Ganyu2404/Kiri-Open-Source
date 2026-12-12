// Words that a game shows as a picture: changing the text alone changes nothing on screen.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

public static class PictureTexts
{
	// The words, and the name of the picture that carries them. Checked by looking at the pictures.
	private static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["PRESS ANY BUTTON"] = "startTex",
		["コンペティション"] = "topmenu_mode",
		["Jリーグ"] = "topmenu_mode",
		["マッチ"] = "topmenu_mode",
		["通信対戦"] = "topmenu_mode",
		["トレーニング"] = "topmenu_mode",
		["エディット"] = "topmenu_mode",
		["ギャラリー"] = "topmenu_mode",
		["システム設定"] = "topmenu_mode",
		["MATCH"] = "topmenu_icon",
		["EDIT"] = "topmenu_icon",
		["世界最優秀選手"] = "fs_ending",
		["世界ベストイレブン"] = "fs_ending",
		["交渉結果"] = "lg_result_title",
	};

	// The name to look for in Images, or null when this game has no picture for that text.
	public static string? Find(Project project, string original)
	{
		if (project.Index == null || !Known.TryGetValue(original.Trim(), out string? name))
		{
			return null;
		}
		return project.Index.Images.Any((ImageEntry i) => i.Id.EndsWith("|" + name, StringComparison.Ordinal)) ? name : null;
	}
}
