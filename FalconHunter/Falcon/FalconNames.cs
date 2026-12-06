using System;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// A tamed falcon's name, given with the game's own rename (the Alt Place key + Use on it), and the messages about it:
/// "Your falcon ..." while it has no name, "Skadi ..." once it has one. Each message has two texts in the translations:
/// falcon_X and falcon_named_X, the second with the name as {0} (and any further values after it).
/// </summary>
internal static class FalconNames
{
	/// <summary>The name a player gave the falcon ("" if none).</summary>
	internal static string GetName(Component falcon)
	{
		Tameable tameable = falcon != null ? falcon.GetComponent<Tameable>() : null;
		if (tameable == null)
		{
			return "";
		}
		// GetText reads the saved name through the game's filter for names players type
		string name = tameable.GetText();
		return string.IsNullOrEmpty(name) ? "" : name.RemoveRichTextTags().Trim();
	}

	/// <summary>The falcon's name, or "Falcon" when it has none.</summary>
	internal static string GetDisplayName(Component falcon)
	{
		string name = GetName(falcon);
		return name.Length > 0 ? name : Localization.instance.Localize("$enemy_falcon");
	}

	/// <summary>
	/// The message falcon_<paramref name="message"/> ("Your falcon ...", with <paramref name="values"/> as {0}, {1} ...),
	/// or falcon_named_<paramref name="message"/> when the falcon has a name (the name as {0}, the values after it).
	/// </summary>
	internal static string Text(Component falcon, string message, params object[] values)
	{
		values = values ?? Array.Empty<object>();
		string name = GetName(falcon);
		if (name.Length == 0)
		{
			return Translations.T("falcon_" + message, values);
		}
		object[] withName = new object[values.Length + 1];
		withName[0] = name;
		Array.Copy(values, 0, withName, 1, values.Length);
		return Translations.T("falcon_named_" + message, withName);
	}

	/// <summary>Shows the message (see <see cref="Text"/>) top left, when <paramref name="player"/> is this game's player.</summary>
	internal static void Tell(Player player, Component falcon, string message, params object[] values)
	{
		if (player != null && player == Player.m_localPlayer && message != null)
		{
			player.Message(MessageHud.MessageType.TopLeft, Text(falcon, message, values), 0, null);
		}
	}
}
