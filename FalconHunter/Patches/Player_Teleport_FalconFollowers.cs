using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// Falcons go through portals with the player they follow. When the local player steps through a portal (a long
/// teleport, not a dungeon door), the tamed falcons following them within <see cref="TakeAlongRange"/> are noted; when
/// the player arrives, those falcons are brought to them, run by this game, on the ground beside them (from where they
/// take off and follow as usual). A falcon on a nesting box perch, on an arm, or told to stay stays behind.
/// </summary>
internal static class Player_Teleport_FalconFollowers
{
	// Wide enough for a falcon out hunting around the player (the hunt range goes up to 40 m)
	private const float TakeAlongRange = 50f;

	// Where the falcons land, in front of the player, side by side
	private const float ArrivalAhead = 1.5f;
	private const float ArrivalSpacing = 1.2f;

	private static readonly List<ZDOID> s_travelling = new List<ZDOID>();

	[HarmonyPatch(typeof(Player), nameof(Player.TeleportTo))]
	private static class Start
	{
		private static void Postfix(Player __instance, bool distantTeleport, bool __result)
		{
			if (__result && distantTeleport && __instance == Player.m_localPlayer)
			{
				NoteFollowers(__instance);
			}
		}
	}

	[HarmonyPatch(typeof(Player), "UpdateTeleport")]
	private static class End
	{
		private static void Prefix(Player __instance, out bool __state)
		{
			__state = __instance.IsTeleporting();
		}

		private static void Postfix(Player __instance, bool __state)
		{
			if (__state && !__instance.IsTeleporting() && __instance == Player.m_localPlayer)
			{
				BringFollowers(__instance);
			}
		}
	}

	private static void NoteFollowers(Player player)
	{
		s_travelling.Clear();
		string playerName = player.GetPlayerName();
		foreach (Character character in Character.GetAllCharacters())
		{
			if (character == null || character.IsDead() || !character.IsTamed() || !character.gameObject.name.StartsWith(AddPrefabs.FalconName))
			{
				continue;
			}
			ShoulderFalcon shoulder = character.GetComponent<ShoulderFalcon>();
			FalconNestPerch perch = character.GetComponent<FalconNestPerch>();
			ZNetView view = character.GetComponent<ZNetView>();
			if (shoulder == null || shoulder.IsOnShoulder || shoulder.IsOnOtherPlayersArm || (perch != null && perch.IsPerched()) || view == null || !view.IsValid())
			{
				continue;
			}
			if (shoulder.GetFollowName() != playerName || Vector3.Distance(character.transform.position, player.transform.position) > TakeAlongRange)
			{
				continue;
			}
			s_travelling.Add(view.GetZDO().m_uid);
		}
		if (s_travelling.Count > 0)
		{
			Jotunn.Logger.LogDebug($"[Portal] {s_travelling.Count} falcon(s) going through the portal with {playerName}");
		}
	}

	private static void BringFollowers(Player player)
	{
		if (s_travelling.Count == 0 || ZDOMan.instance == null || ZNetScene.instance == null)
		{
			s_travelling.Clear();
			return;
		}
		int index = 0;
		foreach (ZDOID id in s_travelling)
		{
			ZDO zdo = ZDOMan.instance.GetZDO(id);
			if (zdo == null)
			{
				// Gone meanwhile (killed, say)
				continue;
			}
			Vector3 spot = ArrivalSpot(player, index++, s_travelling.Count);
			// This game runs it from here on, as it runs the player it follows
			zdo.SetOwner(ZDOMan.GetSessionID());
			GameObject falcon = ZNetScene.instance.FindInstance(id);
			if (falcon != null)
			{
				// Still loaded (a short trip): moved as it is
				falcon.transform.position = spot;
				Rigidbody body = falcon.GetComponent<Rigidbody>();
				if (body != null)
				{
					body.position = spot;
					if (!body.isKinematic)
					{
						body.linearVelocity = Vector3.zero;
					}
				}
			}
			else
			{
				// Unloaded where it was: it is loaded here, on the ground, out of the flight it was in there
				zdo.Set(FalconFlightBehavior.ZDO_FLIGHT_MODE, 0);
			}
			zdo.SetPosition(spot);
		}
		Jotunn.Logger.LogDebug($"[Portal] {index} falcon(s) arrived with {player.GetPlayerName()}");
		s_travelling.Clear();
	}

	// In front of the player, on the floor or ground there (not inside a slope or a step)
	private static Vector3 ArrivalSpot(Player player, int index, int count)
	{
		Transform body = player.transform;
		float across = (index - (count - 1) * 0.5f) * ArrivalSpacing;
		Vector3 spot = body.position + body.forward * ArrivalAhead + body.right * across;
		if (Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 5f, GroundMask, QueryTriggerInteraction.Ignore))
		{
			spot.y = hit.point.y;
		}
		else if (ZoneSystem.instance != null)
		{
			spot.y = Mathf.Max(spot.y, ZoneSystem.instance.GetGroundHeight(spot));
		}
		return spot + Vector3.up * 0.2f;
	}

	private static int s_groundMask;

	private static int GroundMask => s_groundMask != 0 ? s_groundMask : (s_groundMask = LayerMask.GetMask("Default", "static_solid", "terrain", "piece", "vehicle"));
}
