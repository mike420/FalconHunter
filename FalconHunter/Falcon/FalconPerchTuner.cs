using System.Globalization;
using System.Text;
using BepInEx;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// The perch editor: moves and turns the falcon on your arm while you watch, so its place can be set without restarting
/// the game. Switched on and off with the console command falconperch. While on:
/// Up/Down arrows move it forward/back, Left/Right arrows to your left/right, Page Up/Down up/down, Insert/Delete turn it;
/// hold Shift for bigger steps. Home copies the values to the clipboard and the log, as the lines they are in the code
/// (FalconArm and ShoulderFalcon), to paste there. The changes last until the game is closed.
/// </summary>
internal static class FalconPerchTuner
{
	private const float Step = 0.005f;
	private const float YawStep = 5f;
	private const float BigStepFactor = 5f;
	// A held key repeats after this long, this often
	private const float RepeatDelay = 0.35f;
	private const float RepeatInterval = 0.06f;

	private static readonly KeyCode[] Keys =
	{
		KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
		KeyCode.PageUp, KeyCode.PageDown, KeyCode.Insert, KeyCode.Delete
	};

	// The values the game started with, for reset
	private static readonly float StartForward = FalconArm.PerchForward;
	private static readonly float StartSide = FalconArm.PerchSide;
	private static readonly float StartAbove = FalconArm.PerchAbove;
	private static readonly float StartYaw = ShoulderFalcon.PerchYaw;

	private static bool s_on;
	private static KeyCode s_heldKey = KeyCode.None;
	private static float s_nextRepeat;
	private static GUIStyle s_style;

	internal static void AddCommand()
	{
		CommandManager.Instance.AddConsoleCommand(new PerchCommand());
	}

	internal static void Tick()
	{
		if (!s_on || Player.m_localPlayer == null || Typing())
		{
			s_heldKey = KeyCode.None;
			return;
		}
		if (UnityInput.Current.GetKeyDown(KeyCode.Home))
		{
			Copy();
		}
		foreach (KeyCode key in Keys)
		{
			if (UnityInput.Current.GetKeyDown(key))
			{
				s_heldKey = key;
				s_nextRepeat = Time.unscaledTime + RepeatDelay;
				Nudge(key);
			}
		}
		if (s_heldKey != KeyCode.None)
		{
			if (!UnityInput.Current.GetKey(s_heldKey))
			{
				s_heldKey = KeyCode.None;
			}
			else if (Time.unscaledTime >= s_nextRepeat)
			{
				s_nextRepeat = Time.unscaledTime + RepeatInterval;
				Nudge(s_heldKey);
			}
		}
	}

	// Not while a text field, the chat, the console or a menu has the keys
	private static bool Typing()
	{
		return global::Console.IsVisible() || (Chat.instance != null && Chat.instance.HasFocus()) || TextInput.IsVisible()
			|| Menu.IsVisible() || InventoryGui.IsVisible() || Minimap.IsOpen();
	}

	private static void Nudge(KeyCode key)
	{
		bool big = UnityInput.Current.GetKey(KeyCode.LeftShift) || UnityInput.Current.GetKey(KeyCode.RightShift);
		float step = big ? Step * BigStepFactor : Step;
		float yawStep = big ? YawStep * 3f : YawStep;
		switch (key)
		{
			case KeyCode.UpArrow: FalconArm.PerchForward += step; break;
			case KeyCode.DownArrow: FalconArm.PerchForward -= step; break;
			case KeyCode.RightArrow: FalconArm.PerchSide += step; break;
			case KeyCode.LeftArrow: FalconArm.PerchSide -= step; break;
			case KeyCode.PageUp: FalconArm.PerchAbove += step; break;
			case KeyCode.PageDown: FalconArm.PerchAbove -= step; break;
			// Insert turns it to your right (clockwise from above), Delete to your left
			case KeyCode.Insert: ShoulderFalcon.PerchYaw = Mathf.Repeat(ShoulderFalcon.PerchYaw + yawStep + 180f, 360f) - 180f; break;
			case KeyCode.Delete: ShoulderFalcon.PerchYaw = Mathf.Repeat(ShoulderFalcon.PerchYaw - yawStep + 180f, 360f) - 180f; break;
		}
	}

	private static string Code()
	{
		StringBuilder text = new StringBuilder();
		text.AppendLine("// FalconArm.cs");
		text.AppendLine(Line("PerchAbove", FalconArm.PerchAbove));
		text.AppendLine(Line("PerchForward", FalconArm.PerchForward));
		text.AppendLine(Line("PerchSide", FalconArm.PerchSide));
		text.AppendLine("// ShoulderFalcon.cs");
		text.Append(Line("PerchYaw", ShoulderFalcon.PerchYaw));
		return text.ToString();
	}

	private static string Line(string name, float value)
	{
		// (Always with a decimal point, whatever the computer's language: it is code)
		return "internal static float " + name + " = " + (Mathf.Round(value * 1000f) / 1000f).ToString(CultureInfo.InvariantCulture) + "f;";
	}

	private static void Copy()
	{
		string code = Code();
		GUIUtility.systemCopyBuffer = code;
		Jotunn.Logger.LogInfo("Falcon perch values (copied to the clipboard):\n" + code);
		Player.m_localPlayer?.Message(MessageHud.MessageType.TopLeft, "Falcon perch values copied to the clipboard and the log");
	}

	private static void Reset()
	{
		FalconArm.PerchForward = StartForward;
		FalconArm.PerchSide = StartSide;
		FalconArm.PerchAbove = StartAbove;
		ShoulderFalcon.PerchYaw = StartYaw;
	}

	internal static void OnGUI()
	{
		if (!s_on || Player.m_localPlayer == null)
		{
			return;
		}
		if (s_style == null)
		{
			s_style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 14, padding = new RectOffset(10, 10, 8, 8) };
			s_style.normal.textColor = Color.white;
		}
		CultureInfo c = CultureInfo.InvariantCulture;
		string text =
			"Falcon perch editor\n" +
			$"Forward  {FalconArm.PerchForward.ToString("0.000", c)} m   (Up / Down)\n" +
			$"Side     {FalconArm.PerchSide.ToString("0.000", c)} m   (Right / Left)\n" +
			$"Up       {FalconArm.PerchAbove.ToString("0.000", c)} m   (Page Up / Page Down)\n" +
			$"Turn     {ShoulderFalcon.PerchYaw.ToString("0", c)}°   (Insert / Delete)\n" +
			"Shift: bigger steps.  Home: copy the values.\n" +
			(ShoulderFalcon.AnyOnArm() ? "" : "(No falcon on your arm: wear the Falconry Glove and hold the Mount Key to call it.)\n") +
			"Off: the console command falconperch.";
		GUI.Box(new Rect(20f, 160f, 420f, 170f), text, s_style);
	}

	private class PerchCommand : ConsoleCommand
	{
		public override string Name => "falconperch";

		public override string Help => "Falcon perch editor: on/off (no argument), reset, or print the values";

		public override void Run(string[] args)
		{
			string what = args.Length > 0 ? args[0].ToLowerInvariant() : "";
			switch (what)
			{
				case "reset":
					Reset();
					global::Console.instance.Print("Falcon perch values reset to what the game started with.");
					break;
				case "print":
					Copy();
					global::Console.instance.Print(Code());
					break;
				default:
					s_on = !s_on;
					global::Console.instance.Print(s_on
						? "Falcon perch editor on: arrow keys, Page Up/Down and Insert/Delete move and turn the falcon on your arm (Shift: bigger steps); Home copies the values. Close the console to use the keys."
						: "Falcon perch editor off.");
					break;
			}
		}
	}
}
