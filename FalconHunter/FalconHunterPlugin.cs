using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Jotunn.Managers;
using Jotunn.Utils;
using UnityEngine;

namespace FalconHunter;

[BepInPlugin(PluginGUID, PluginName, PluginVersion)]
[BepInDependency("com.jotunn.jotunn", BepInDependency.DependencyFlags.HardDependency)]
[NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
public class FalconHunterPlugin : BaseUnityPlugin
{
	public const string PluginName = "FalconHunter";
	public const string PluginVersion = "1.0.2";
	public const string PluginAuthor = "MagicMike";
	internal const string PluginGUID = "MagicMike.FalconHunter";
	internal const string PluginCopy = "Copyright © MagicMike 2026";
	public const string PluginLink = "https://discord.gg/mnr36G6J4x";

	internal static ConfigFileWatcher ConfigFileWatcher;

	private Harmony harmony;

	public void Awake()
	{
		ConfigFileWatcher = new ConfigFileWatcher(Config, 1000L);
		Config.SaveOnConfigSet = false;
		MainConfig.InitConfigs(Config);

		MagicMike.ModSettings.ModSettings.Init(this);

		Config.Save();
		// Saved on every change from here on, so a setting changed in any config editor (Configuration Manager, ...) is kept
		Config.SaveOnConfigSet = true;

		// Translations are only shown on clients (a dedicated server has no graphics device)
		if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
		{
			Translations.Load(this);
		}

		if (MainConfig.modEnabled.Value)
		{
			AddPrefabs.LoadAssetBundle();
			PrefabManager.OnVanillaPrefabsAvailable += LoadFalcons;
		}

		harmony = Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly(), PluginGUID);

		FalconListCommand.AddCommand();
		FalconPerchTuner.AddCommand();
	}

	private void LoadFalcons()
	{
		try
		{
			AddPrefabs.Load();
		}
		catch (System.Exception ex)
		{
			Jotunn.Logger.LogError("Exception caught while loading FalconHunter prefabs: " + ex);
		}
		finally
		{
			PrefabManager.OnVanillaPrefabsAvailable -= LoadFalcons;
		}
	}

	private void Update()
	{
		Translations.Tick();
		ShoulderFalcon.TickInput();
		FalconHud.Tick();
		FalconPerchTuner.Tick();
	}

	private void OnGUI()
	{
		FalconPerchTuner.OnGUI();
	}

	private void OnDestroy()
	{
		Translations.Unload();
		harmony?.UnpatchSelf();
	}
}
