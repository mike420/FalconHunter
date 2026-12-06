using System.Collections.Generic;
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
/// Position X and Position Y settings.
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
	private const float Width = 280f;
	private const float RowHeight = 38f;
	private const float RowGap = 4f;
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
		row.Name = Widgets.Label(back.transform, "", 15f, NameColor, TextAlignmentOptions.MidlineLeft, bold: true);
		Widgets.Place(row.Name.gameObject, new Vector2(0f, 0.4f), new Vector2(0.52f, 1f), new Vector2(8f, 0f), new Vector2(0f, -2f));
		row.State = Widgets.Label(back.transform, "", 13f, StateColor, TextAlignmentOptions.MidlineRight);
		Widgets.Place(row.State.gameObject, new Vector2(0.52f, 0.4f), new Vector2(1f, 1f), new Vector2(4f, 0f), new Vector2(-8f, -2f));

		Image bar = Widgets.Box(back.transform, "Health", BarBack);
		bar.raycastTarget = false;
		Widgets.Place(bar.gameObject, new Vector2(0f, 0f), new Vector2(1f, 0.4f), new Vector2(8f, 6f), new Vector2(-8f, -2f));
		row.FillImage = Widgets.Box(bar.transform, "Fill", HealthHigh);
		row.FillImage.raycastTarget = false;
		row.Fill = Widgets.Place(row.FillImage.gameObject, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
		back.gameObject.SetActive(false);
		return row;
	}

	private static void Refresh(Player player)
	{
		// Where the settings put it (its top left corner), or where it is being dragged
		SetAnchor(s_dragging ? s_dragAnchor : new Vector2(MainConfig.hudPositionX?.Value ?? 0.01f, MainConfig.hudPositionY?.Value ?? 0.7f));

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

	// Saves where the panel was let go
	private static void EndDrag()
	{
		if (!s_dragging)
		{
			return;
		}
		s_dragging = false;
		if (MainConfig.hudPositionX != null && MainConfig.hudPositionY != null)
		{
			MainConfig.hudPositionX.Value = s_dragAnchor.x;
			MainConfig.hudPositionY.Value = s_dragAnchor.y;
		}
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
		float height = Mathf.Max(1, shown) * (RowHeight + RowGap) - RowGap;
		return new Vector2(Mathf.Clamp(anchor.x, 0f, Mathf.Max(0f, 1f - Width / rect.width)), Mathf.Clamp(anchor.y, Mathf.Min(1f, height / rect.height), 1f));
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
		default:
			return Translations.T("falcon_state_following");
		}
	}
}
