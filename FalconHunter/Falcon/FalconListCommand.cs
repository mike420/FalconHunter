using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// Dev tool, the console command falcons: every falcon in the area the game counts for the Wild Spawns Maximum (the zones
/// round you, from the saved world data, so loaded or not), with where it is, how far, and whether it is tamed or wild.
/// Printed to the console and the log.
/// </summary>
internal static class FalconListCommand
{
	internal static void AddCommand()
	{
		CommandManager.Instance.AddConsoleCommand(new ListCommand());
	}

	private class ListCommand : ConsoleCommand
	{
		public override string Name => "falcons";

		public override string Help => "List the falcons the wild spawn limit counts around you: where, how far, tamed or wild";

		public override void Run(string[] args)
		{
			Player player = Player.m_localPlayer;
			if (player == null || ZDOMan.instance == null || ZNetScene.instance == null)
			{
				global::Console.instance.Print("No player in a world.");
				return;
			}
			// The same area and data the game's spawn check counts
			List<ZDO> zdos = new List<ZDO>();
			ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(player.transform.position), SimulationDistance.OriginalDistance, zdos);
			int hash = AddPrefabs.FalconName.GetStableHashCode();
			int wild = 0;
			int tamed = 0;
			StringBuilder text = new StringBuilder();
			foreach (ZDO zdo in zdos)
			{
				if (zdo == null || zdo.GetPrefab() != hash)
				{
					continue;
				}
				bool isTamed = zdo.GetBool(ZDOVars.s_tamed);
				if (isTamed)
				{
					tamed++;
				}
				else
				{
					wild++;
				}
				Vector3 position = zdo.GetPosition();
				GameObject instance = ZNetScene.instance.FindInstance(zdo.m_uid);
				Character character = instance != null ? instance.GetComponent<Character>() : null;
				string name = zdo.GetString(ZDOVars.s_tamedName);
				text.AppendLine(string.Format(CultureInfo.InvariantCulture,
					"  {0}{1}  at ({2:F0}, {3:F1}, {4:F0})  {5:F0} m away  health {6:F0}  {7}{8}",
					isTamed ? "tamed" : "WILD", string.IsNullOrEmpty(name) ? "" : " \"" + name + "\"",
					position.x, position.y, position.z, Vector3.Distance(position, player.transform.position),
					zdo.GetFloat(ZDOVars.s_health, -1f),
					instance == null ? "not loaded" : character != null && character.IsDead() ? "dead" : "loaded",
					zdo.GetString(ZDOVars.s_follow) is string follow && follow.Length > 0 ? ", follows " + follow : ""));
			}
			string header = string.Format(CultureInfo.InvariantCulture,
				"Falcons counted round you: {0} wild, {1} tamed. Wild Spawns Maximum: {2} (spawning stops at it). Enabled: {3}, chance {4}%, every {5}s, day only.",
				wild, tamed, MainConfig.spawnMaximum.Value, MainConfig.spawnEnabled.Value, MainConfig.spawnChance.Value, MainConfig.spawnInterval.Value);
			global::Console.instance.Print(header + "\n" + text);
			Jotunn.Logger.LogInfo("[falcons] " + header + "\n" + text);
		}
	}
}
