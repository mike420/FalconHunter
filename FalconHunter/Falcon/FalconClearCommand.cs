using System.Collections.Generic;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// Console command "falconclear": removes every wild falcon in the world (loaded or not), so new ones spawn fresh. Tamed
/// falcons are left alone. Host only (the host, or single player).
/// </summary>
internal static class FalconClearCommand
{
	internal static void AddCommand()
	{
		CommandManager.Instance.AddConsoleCommand(new ClearCommand());
	}

	private sealed class ClearCommand : ConsoleCommand
	{
		public override string Name => "falconclear";

		public override string Help => "Removes every wild falcon in the world (tamed ones are left). Host only.";

		public override void Run(string[] args)
		{
			if (ZNet.instance == null || !ZNet.instance.IsServer() || ZDOMan.instance == null || ZNetScene.instance == null)
			{
				Console.instance?.Print("falconclear: only the host (or single player) can run this.");
				return;
			}
			int hash = AddPrefabs.FalconName.GetStableHashCode();
			List<ZDO> wild = new List<ZDO>();
			foreach (ZDO zdo in ZDOMan.instance.m_objectsByID.Values)
			{
				if (zdo != null && zdo.GetPrefab() == hash && !zdo.GetBool(ZDOVars.s_tamed))
				{
					wild.Add(zdo);
				}
			}
			foreach (ZDO zdo in wild)
			{
				zdo.SetOwner(ZDOMan.GetSessionID());
				GameObject instance = ZNetScene.instance.FindInstance(zdo.m_uid);
				if (instance != null)
				{
					ZNetScene.instance.Destroy(instance);
				}
				else
				{
					ZDOMan.instance.DestroyZDO(zdo);
				}
			}
			string message = $"[falconclear] Removed {wild.Count} wild falcon(s). Tamed falcons are untouched.";
			Jotunn.Logger.LogInfo(message);
			Console.instance?.Print(message);
		}
	}
}
