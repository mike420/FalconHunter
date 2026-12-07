using System.Collections.Generic;
using BepInEx.Configuration;
using MagicMike.ModSettings;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FalconHunter;

/// <summary>
/// A small panel on the HUD (the Status HUD settings) with each tamed falcon following the local player: its name and
/// level, what it is doing, how far away it is when it is away, and a bar of its health. Built on the game's HUD, so it
/// hides with it, and built again when the game makes a new HUD (each time a world is loaded). Reads only what every
/// game sees (the falcons' saved data), so it shows falcons run by another player's game too. While the Escape menu is
/// open (the mouse cursor shows) it can be dragged with the left mouse button; where it is let go is saved to the
/// Position X and Position Y settings. Until then (both settings below 0, as they start) it sits under the minimap. It is
/// always as wide as the minimap: it is laid out for the game's own minimap, 200 across, and scaled to the real one.
/// </summary>
internal static class FalconHud
{
	private sealed class Row
	{
		public GameObject Root;
		public TMP_Text Name;
		public TMP_Text State;
		public RectTransform Fill;
		public Image FillImage;
	}

	private const int MaxRows = 4;
	// Laid out for the game's minimap frame, 200 across; the whole panel is then scaled to the minimap's real width
	private const float Width = 200f;
	private const float RowHeight = 38f;
	private const float RowGap = 4f;
	// Under the minimap: this far below its frame
	private const float GapUnderMap = 52f;
	// The game's minimap frame, from the screen's top right corner, for when the minimap isn't there
	private const float MapMargin = 40f;
	private const float RefreshInterval = 0.25f;

	// Distance shown from this far away
	private const float ShowDistanceFrom = 15f;

	private static readonly Color Background = new Color(0f, 0f, 0f, 0.45f);
	private static readonly Color BarBack = new Color(0f, 0f, 0f, 0.6f);
	private static readonly Color HealthHigh = new Color(0.36f, 0.7f, 0.2f, 1f);
	private static readonly Color HealthMid = new Color(0.86f, 0.66f, 0.16f, 1f);
	private static readonly Color HealthLow = new Color(0.82f, 0.18f, 0.12f, 1f);
	private static readonly Color NameColor = new Color(0.92f, 0.78f, 0.52f, 1f);
	private static readonly Color StateColor = new Color(0.8f, 0.8f, 0.8f, 1f);
	// "Hungry" after what it is doing (the game's own word, in the game's language)
	private const string HungryColor = "#E0A040";

	private static RectTransform s_panel;
	private static Row[] s_rows;
	private static float s_nextRefresh;
	private static readonly List<ShoulderFalcon> s_falcons = new List<ShoulderFalcon>();

	// Dragging the panel: where it is (its top left corner, as a share of the screen) and where in it it was taken
	private static bool s_dragging;
	private static Vector2 s_dragAnchor;
	private static Vector2 s_dragGrab;

	/// <summary>Called every frame by the plugin.</summary>
	internal static void Tick()
	{
		Hud hud = Hud.instance;
		Player player = Player.m_localPlayer;
		if (hud == null || hud.m_rootObject == null || player == null || !(MainConfig.modEnabled?.Value ?? true) || !(MainConfig.hudShow?.Value ?? true))
		{
			if (s_panel != null)
			{
				s_panel.gameObject.SetActive(false);
			}
			EndDrag();
			return;
		}
		UpdateDrag();
		if (Time.unscaledTime < s_nextRefresh && s_panel != null)
		{
			return;
		}
		s_nextRefresh = Time.unscaledTime + RefreshInterval;
		if (s_panel == null)
		{
			// (Gone with the old HUD when a world was left)
			Build(hud.m_rootObject.transform);
		}
		Refresh(player);
	}

	private static void Build(Transform parent)
	{
		GameObject panel = Widgets.Child(parent, "FalconHunter_Status");
		s_panel = (RectTransform)panel.transform;
		s_panel.pivot = new Vector2(0f, 1f);
		s_panel.sizeDelta = new Vector2(Width, MaxRows * (RowHeight + RowGap));
		s_rows = new Row[MaxRows];
		for (int i = 0; i < MaxRows; i++)
		{
			s_rows[i] = BuildRow(s_panel, i);
		}
	}

	private static Row BuildRow(Transform parent, int index)
	{
		Image back = Widgets.Box(parent, "Falcon" + index, Background);
		back.raycastTarget = false;
		RectTransform rect = (RectTransform)back.transform;
		rect.anchorMin = new Vector2(0f, 1f);
		rect.anchorMax = new Vector2(1f, 1f);
		rect.pivot = new Vector2(0.5f, 1f);
		rect.offsetMin = new Vector2(0f, -(index + 1) * RowHeight - index * RowGap);
		rect.offsetMax = new Vector2(0f, -index * (RowHeight + RowGap));

		Row row = new Row { Root = back.gameObject };
		// One line of name and level (left) and what it is doing (right), and under it a thin health bar
		row.Name = Widgets.Label(back.transform, "", 14f, NameColor, TextAlignmentOptions.MidlineLeft, bold: true);
		Widgets.Place(row.Name.gameObject, new Vector2(0f, 1f), new Vector2(0.55f, 1f), new Vector2(8f, -23f), new Vector2(0f, -3f));
		row.State = Widgets.Label(back.transform, "", 12f, StateColor, TextAlignmentOptions.MidlineRight);
		Widgets.Place(row.State.gameObject, new Vector2(0.55f, 1f), new Vector2(1f, 1f), new Vector2(2f, -23f), new Vector2(-8f, -3f));

		Image bar = Widgets.Box(back.transform, "Health", BarBack);
		bar.raycastTarget = false;
		Widgets.Place(bar.gameObject, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(8f, 6f), new Vector2(-8f, 13f));
		row.FillImage = Widgets.Box(bar.transform, "Fill", HealthHigh);
		row.FillImage.raycastTarget = false;
		row.Fill = Widgets.Place(row.FillImage.gameObject, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
		back.gameObject.SetActive(false);
		return row;
	}

	private static void Refresh(Player player)
	{
		// As wide as the minimap; where it is being dragged, or where the settings put it (its top left corner), or under
		// the minimap
		Vector2 underMap = UnderMinimap(out float scale);
		s_panel.localScale = new Vector3(scale, scale, 1f);
		float x = MainConfig.hudPositionX?.Value ?? -1f;
		float y = MainConfig.hudPositionY?.Value ?? -1f;
		SetAnchor(s_dragging ? s_dragAnchor : x < 0f || y < 0f ? underMap : new Vector2(x, y));

		s_falcons.Clear();
		if (!player.IsDead())
		{
			string playerName = player.GetPlayerName();
			foreach (ShoulderFalcon falcon in ShoulderFalcon.All)
			{
				Character character = falcon != null ? falcon.Falcon : null;
				if (character != null && character.IsTamed() && !character.IsDead() && falcon.View != null && falcon.View.IsValid() && falcon.GetFollowName() == playerName)
				{
					s_falcons.Add(falcon);
				}
			}
		}
		Vector3 position = player.transform.position;
		s_falcons.Sort((a, b) => Vector3.Distance(a.transform.position, position).CompareTo(Vector3.Distance(b.transform.position, position)));

		s_panel.gameObject.SetActive(s_falcons.Count > 0);
		for (int i = 0; i < MaxRows; i++)
		{
			Row row = s_rows[i];
			if (i >= s_falcons.Count)
			{
				row.Root.SetActive(false);
				continue;
			}
			ShoulderFalcon falcon = s_falcons[i];
			Character character = falcon.Falcon;
			string name = FalconNames.GetDisplayName(falcon);
			if (FalconLevel.Enabled)
			{
				name += " <size=80%><color=#C8B89A>" + Translations.T("falcon_level_short", FalconLevel.GetLevel(falcon)) + "</color></size>";
			}
			row.Name.text = name;
			string state = StateText(falcon);
			// Hungry: fed again by a meal (food near it, on its perch, or from your inventory on your arm), which heals it.
			// (Read from its saved data, so it shows for a falcon run by another player's game too)
			Tameable tameable = falcon.GetComponent<Tameable>();
			if (tameable != null && tameable.IsHungry())
			{
				state += " <color=" + HungryColor + ">" + Localization.instance.Localize("$hud_tamehungry") + "</color>";
			}
			float distance = Vector3.Distance(falcon.transform.position, position);
			if (distance >= ShowDistanceFrom && !falcon.IsOnShoulder && !falcon.IsOnOtherPlayersArm)
			{
				state += $" <color=#A0A0A0>{distance:0} m</color>";
			}
			row.State.text = state;
			float max = character.GetMaxHealth();
			float health = max > 0f ? Mathf.Clamp01(character.GetHealth() / max) : 0f;
			row.Fill.anchorMax = new Vector2(health, 1f);
			row.FillImage.color = health > 0.5f ? HealthHigh : health > 0.25f ? HealthMid : HealthLow;
			row.Root.SetActive(true);
		}
	}

	// Where its top left corner goes to sit under the minimap's frame (as a share of the screen), and the scale that makes
	// it as wide as the frame. Read from the minimap itself, so it follows any screen, UI scale or other mod's minimap
	private static Vector2 UnderMinimap(out float scale)
	{
		RectTransform screen = s_panel.parent as RectTransform;
		Minimap minimap = Minimap.instance;
		RectTransform frame = minimap != null && minimap.m_smallRoot != null ? minimap.m_smallRoot.transform as RectTransform : null;
		scale = 1f;
		if (screen == null || screen.rect.width <= 0f || screen.rect.height <= 0f)
		{
			return new Vector2(0.8f, 0.7f);
		}
		Rect rect = screen.rect;
		Vector2 corner;
		if (frame != null)
		{
			Vector3[] corners = new Vector3[4];
			frame.GetWorldCorners(corners);
			Vector2 bottomLeft = screen.InverseTransformPoint(corners[0]);
			Vector2 topRight = screen.InverseTransformPoint(corners[2]);
			float width = topRight.x - bottomLeft.x;
			if (width > 1f)
			{
				scale = width / Width;
			}
			corner = new Vector2(bottomLeft.x, bottomLeft.y - GapUnderMap * scale);
		}
		else
		{
			corner = new Vector2(rect.xMax - MapMargin - Width, rect.yMax - MapMargin - Width - GapUnderMap);
		}
		return new Vector2((corner.x - rect.xMin) / rect.width, (corner.y - rect.yMin) / rect.height);
	}

	private static void SetAnchor(Vector2 anchor)
	{
		s_panel.anchorMin = anchor;
		s_panel.anchorMax = anchor;
		s_panel.anchoredPosition = Vector2.zero;
	}

	// The left mouse button pressed on the panel while the Escape menu is open takes it; it follows the mouse until let go
	private static void UpdateDrag()
	{
		if (s_panel == null || !s_panel.gameObject.activeInHierarchy || !IsMenuOpen())
		{
			EndDrag();
			return;
		}
		RectTransform screen = s_panel.parent as RectTransform;
		Canvas canvas = s_panel.GetComponentInParent<Canvas>();
		if (screen == null || canvas == null)
		{
			return;
		}
		Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
		Vector2 mouse = ZInput.pointerPosition;
		if (!s_dragging)
		{
			if (ZInput.GetMouseButtonDown(0) && IsOverRow(mouse, camera)
				&& ToScreenShare(screen, mouse, camera, out Vector2 grabbed))
			{
				s_dragging = true;
				s_dragAnchor = s_panel.anchorMin;
				s_dragGrab = grabbed - s_dragAnchor;
			}
			return;
		}
		if (!ZInput.GetMouseButton(0))
		{
			EndDrag();
			return;
		}
		if (ToScreenShare(screen, mouse, camera, out Vector2 share))
		{
			s_dragAnchor = Clamp(screen, share - s_dragGrab);
			SetAnchor(s_dragAnchor);
		}
	}

	// The Escape menu's own page is showing (not its settings, or a dialog asking to quit or log out, whose clicks are
	// theirs)
	private static bool IsMenuOpen()
	{
		Menu menu = Menu.instance;
		return menu != null && menu.m_root != null && menu.m_root.gameObject.activeSelf && menu.m_settingsInstance == null
			&& (menu.m_menuDialog == null || menu.m_menuDialog.gameObject.activeSelf)
			&& (menu.m_quitDialog == null || !menu.m_quitDialog.gameObject.activeSelf)
			&& (menu.m_logoutDialog == null || !menu.m_logoutDialog.gameObject.activeSelf);
	}

	// Saves where the panel was let go, to the config file: written out here too, as saving on every change
	// (Config.SaveOnConfigSet) is off while the mod settings panel is open, and then setting the values alone would keep
	// them only until the game is closed
	private static void EndDrag()
	{
		if (!s_dragging)
		{
			return;
		}
		s_dragging = false;
		ConfigEntry<float> x = MainConfig.hudPositionX;
		ConfigEntry<float> y = MainConfig.hudPositionY;
		if (x == null || y == null || (Mathf.Approximately(x.Value, s_dragAnchor.x) && Mathf.Approximately(y.Value, s_dragAnchor.y)))
		{
			return;
		}
		x.Value = s_dragAnchor.x;
		y.Value = s_dragAnchor.y;
		x.ConfigFile.Save();
	}

	// On one of the rows shown (the panel itself is as tall as all of them)
	private static bool IsOverRow(Vector2 mouse, Camera camera)
	{
		foreach (Row row in s_rows)
		{
			if (row.Root.activeSelf && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)row.Root.transform, mouse, camera))
			{
				return true;
			}
		}
		return false;
	}

	private static bool ToScreenShare(RectTransform screen, Vector2 mouse, Camera camera, out Vector2 share)
	{
		share = Vector2.zero;
		Rect rect = screen.rect;
		if (rect.width <= 0f || rect.height <= 0f || !RectTransformUtility.ScreenPointToLocalPointInRectangle(screen, mouse, camera, out Vector2 local))
		{
			return false;
		}
		share = new Vector2((local.x - rect.xMin) / rect.width, (local.y - rect.yMin) / rect.height);
		return true;
	}

	// Kept on the screen: all its width, and the rows shown
	private static Vector2 Clamp(RectTransform screen, Vector2 anchor)
	{
		Rect rect = screen.rect;
		int shown = 0;
		foreach (Row row in s_rows)
		{
			shown += row.Root.activeSelf ? 1 : 0;
		}
		float scale = s_panel.localScale.x;
		float height = (Mathf.Max(1, shown) * (RowHeight + RowGap) - RowGap) * scale;
		return new Vector2(Mathf.Clamp(anchor.x, 0f, Mathf.Max(0f, 1f - Width * scale / rect.width)), Mathf.Clamp(anchor.y, Mathf.Min(1f, height / rect.height), 1f));
	}

	private static string StateText(ShoulderFalcon falcon)
	{
		if (falcon.IsOnShoulder || falcon.IsOnOtherPlayersArm)
		{
			return Translations.T("falcon_state_arm");
		}
		switch (FalconFlightBehavior.GetState(falcon.View))
		{
		case FalconFlightBehavior.FalconState.Hunting:
			return Translations.T("falcon_state_hunting");
		case FalconFlightBehavior.FalconState.Retrieving:
			return Translations.T("falcon_state_retrieving");
		case FalconFlightBehavior.FalconState.Returning:
			return Translations.T("falcon_state_returning");
		case FalconFlightBehavior.FalconState.Defending:
			return Translations.T("falcon_state_defending");
		case FalconFlightBehavior.FalconState.Eating:
			return Translations.T("falcon_state_eating");
		default:
			return Translations.T("falcon_state_following");
		}
	}
}
