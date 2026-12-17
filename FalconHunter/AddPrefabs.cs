using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.Audio;

namespace FalconHunter;

// The prefabs are built in the Unity project E:\Unity_Projects\FalconHunter (Falcon Hunter > Build Prefabs and AssetBundle)
internal static class AddPrefabs
{
	private const string BundleName = "falconhunter";

	internal const string FalconName = "FH_Falcon";
	internal const string EggName = "FH_FalconEgg";
	internal const string NestBoxName = "FH_Nest_Box";
	internal const string AviaryName = "FH_Aviary";

	// The game's taming hearts without their sound: taming the falcon is silent
	internal const string SilentTamedEffectName = "FH_fx_creature_tamed_silent";

	private static readonly string[] SoundNames = { "FH_SFX_Squawk", "FH_SFX_Chirp", "FH_SFX_Death", "FH_SFX_Hit", "FH_SFX_Whistle" };

	// What it eats to be tamed
	internal static readonly string[] FoodItemNames = { "RawMeat", "DeerMeat", "NeckTail", "HareMeat" };

	private static AssetBundle s_bundle;

	private static CustomCreature s_falcon;

	public static void LoadAssetBundle()
	{
		// Read the whole embedded bundle into memory and load it from there, so no stream has to stay open
		Assembly assembly = Assembly.GetExecutingAssembly();
		string resource = Array.Find(assembly.GetManifestResourceNames(), name => name.EndsWith("." + BundleName, StringComparison.Ordinal));
		if (resource != null)
		{
			using (Stream stream = assembly.GetManifestResourceStream(resource))
			using (MemoryStream memory = new MemoryStream())
			{
				stream.CopyTo(memory);
				s_bundle = AssetBundle.LoadFromMemory(memory.ToArray());
			}
		}
		if (s_bundle == null)
		{
			Jotunn.Logger.LogError("Failed to load asset bundle with name: " + BundleName);
		}
	}

	public static void Load()
	{
		if (s_bundle == null)
		{
			return;
		}

		// Sounds first: the falcon patches look them up in ZNetScene
		AudioMixerGroup sfxMixer = FindGameSfxMixer();
		foreach (string name in SoundNames)
		{
			GameObject prefab = LoadPrefab(name);
			if (prefab != null)
			{
				foreach (AudioSource source in prefab.GetComponentsInChildren<AudioSource>(true))
				{
					// Through the game's sound effects mixer, as its own sounds are, so its volume settings apply to them
					source.outputAudioMixerGroup = sfxMixer;
					// Started by FalconSoundVolume once it has its volume setting
					source.playOnAwake = false;
					FalconSoundVolume volume = source.gameObject.AddComponent<FalconSoundVolume>();
					volume.m_sound = name;
					volume.m_baseVolume = source.volume;
				}
				PrefabManager.Instance.AddPrefab(prefab);
			}
		}

		AddSilentTamedEffect();
		AddEgg();
		AddNestBox();
		AddAviary();
		// (Made from Megingjord and fitted to the player model, which are loaded by now)
		FalconryGlove.Add(s_bundle);
		AddFalcon();
		ApplyEnabled();
		MainConfig.modEnabled.SettingChanged += (sender, e) => ApplyEnabled();
	}

	// With the plugin turned off, its pieces and glove can't be built or made, and no falcons spawn; what is in the world stays
	private static void ApplyEnabled()
	{
		foreach (string name in new[] { NestBoxName, AviaryName })
		{
			Piece piece = PieceManager.Instance.GetPiece(name)?.Piece;
			if (piece != null)
			{
				piece.m_enabled = MainConfig.Enabled;
			}
		}
		Recipe glove = ItemManager.Instance.GetItem(FalconryGlove.ItemName)?.Recipe?.Recipe;
		if (glove != null)
		{
			glove.m_enabled = MainConfig.Enabled;
		}
		if (s_falcon != null)
		{
			ApplySpawnSettings();
		}
	}

	private static void AddSilentTamedEffect()
	{
		GameObject prefab = PrefabManager.Instance.CreateClonedPrefab(SilentTamedEffectName, "fx_creature_tamed");
		if (prefab == null)
		{
			Jotunn.Logger.LogWarning("fx_creature_tamed not found: taming will show no hearts");
			return;
		}
		foreach (ZSFX sound in prefab.GetComponentsInChildren<ZSFX>(true))
		{
			// Its own child object goes; on the effect's root only the sound component does, or the hearts would go too
			if (sound.gameObject == prefab)
			{
				UnityEngine.Object.DestroyImmediate(sound);
			}
			else
			{
				UnityEngine.Object.DestroyImmediate(sound.gameObject);
			}
		}
		foreach (AudioSource source in prefab.GetComponentsInChildren<AudioSource>(true))
		{
			UnityEngine.Object.DestroyImmediate(source);
		}
		PrefabManager.Instance.AddPrefab(prefab);
	}

	// The mixer group the game's creature sounds play through
	private static AudioMixerGroup FindGameSfxMixer()
	{
		foreach (string name in new[] { "sfx_boar_idle", "sfx_deer_idle", "sfx_seagull_idle" })
		{
			AudioSource source = PrefabManager.Instance.GetPrefab(name)?.GetComponentInChildren<AudioSource>(true);
			if (source != null && source.outputAudioMixerGroup != null)
			{
				return source.outputAudioMixerGroup;
			}
		}
		Jotunn.Logger.LogWarning("The game's sound effects mixer wasn't found: falcon sounds ignore the game's volume settings.");
		return null;
	}

	private static GameObject LoadPrefab(string name)
	{
		GameObject prefab = s_bundle.LoadAsset<GameObject>(name);
		if (prefab == null)
		{
			Jotunn.Logger.LogError("Prefab not found in the asset bundle: " + name);
		}
		return prefab;
	}

	private static void AddEgg()
	{
		GameObject prefab = LoadPrefab(EggName);
		if (prefab == null)
		{
			return;
		}

		// Counted by breeding (SpawnSystem.GetNrOfInstances finds items by this tag), so laid eggs count toward the
		// breeding setting's Max Nearby, as the game's chicken eggs do
		prefab.tag = "spawned";

		// Not crafted: every trader sells it (Trader_Start_FalconEgg), at the Price setting
		MainConfig.eggPrice.SettingChanged += Trader_Start_FalconEgg.OnPriceChanged;
		ItemManager.Instance.AddItem(new CustomItem(prefab, fixReference: true));
	}

	// The falcon nesting box: built with the Hammer (Misc) near a Workbench, from 10 Wood and 4 Stone, which it gives
	// back when taken down
	private static void AddNestBox()
	{
		GameObject prefab = LoadPrefab(NestBoxName);
		if (prefab == null)
		{
			return;
		}

		// Holds eggs, and hatches them
		if (prefab.GetComponent<FalconNestBox>() == null)
		{
			prefab.AddComponent<FalconNestBox>();
		}

		// The game's wood sounds: hammered together, hit and broken
		prefab.GetComponent<Piece>().m_placeEffect = GameEffects("sfx_build_hammer_wood");
		WearNTear wear = prefab.GetComponent<WearNTear>();
		if (wear != null)
		{
			wear.m_destroyedEffect = GameEffects("sfx_wood_break");
			wear.m_hitEffect = GameEffects("sfx_wood_hit");
		}

		PieceManager.Instance.AddPiece(new CustomPiece(prefab, fixReference: true, new PieceConfig
		{
			PieceTable = PieceTables.Hammer,
			Category = PieceCategories.Misc,
			CraftingStation = CraftingStations.Workbench,
			Requirements = new[]
			{
				new RequirementConfig { Item = "Wood", Amount = 10, Recover = true },
				new RequirementConfig { Item = "Stone", Amount = 4, Recover = true }
			}
		}));
	}

	// (Being tried out: no settings yet)
	private static void AddAviary()
	{
		GameObject prefab = LoadPrefab(AviaryName);
		if (prefab == null)
		{
			return;
		}

		// Its perches, where falcons set down off the arm go
		if (prefab.GetComponent<FalconAviary>() == null)
		{
			prefab.AddComponent<FalconAviary>();
		}

		// The game's wood sounds: hammered together, hit and broken
		prefab.GetComponent<Piece>().m_placeEffect = GameEffects("sfx_build_hammer_wood");
		WearNTear wear = prefab.GetComponent<WearNTear>();
		if (wear != null)
		{
			wear.m_destroyedEffect = GameEffects("sfx_wood_break");
			wear.m_hitEffect = GameEffects("sfx_wood_hit");
		}

		PieceManager.Instance.AddPiece(new CustomPiece(prefab, fixReference: true, new PieceConfig
		{
			PieceTable = PieceTables.Hammer,
			Category = PieceCategories.Misc,
			CraftingStation = CraftingStations.Workbench,
			Requirements = new[]
			{
				new RequirementConfig { Item = "Wood", Amount = 10, Recover = true }
			}
		}));
	}

	// The game's own effects (by prefab name; any not found are left out)
	private static EffectList GameEffects(params string[] names)
	{
		List<EffectList.EffectData> effects = new List<EffectList.EffectData>();
		foreach (string name in names)
		{
			GameObject effect = PrefabManager.Cache.GetPrefab<GameObject>(name);
			if (effect != null)
			{
				effects.Add(new EffectList.EffectData { m_prefab = effect, m_enabled = true });
			}
			else
			{
				Jotunn.Logger.LogWarning("Effect not found: " + name);
			}
		}
		return new EffectList { m_effectPrefabs = effects.ToArray() };
	}

	private static void AddFalcon()
	{
		GameObject prefab = LoadPrefab(FalconName);
		if (prefab == null)
		{
			return;
		}

		s_falcon = new CustomCreature(prefab, fixReference: true, new CreatureConfig
		{
			Faction = Character.Faction.AnimalsVeg,
			Consumables = FoodItemNames,
			DropConfigs = new[]
			{
				new DropConfig { Item = "Feathers", MinAmount = 2, MaxAmount = 4, Chance = 100f, LevelMultiplier = true }
			},
			SpawnConfigs = new[]
			{
				new SpawnConfig
				{
					Name = "FalconHunter_Falcon",
					Biome = Heightmap.Biome.Meadows | Heightmap.Biome.BlackForest | Heightmap.Biome.Plains | Heightmap.Biome.Mistlands,
					SpawnChance = MainConfig.spawnChance.Value,
					SpawnInterval = MainConfig.spawnInterval.Value,
					MaxSpawned = MainConfig.spawnMaximum.Value,
					MinGroupSize = 1,
					MaxGroupSize = 2,
					SpawnAtDay = true,
					SpawnAtNight = false,
					MinAltitude = -1f,
					MaxAltitude = 1000f,
					GroundOffset = 0.5f,
					MaxLevel = 3
				}
			}
		});
		if (!CreatureManager.Instance.AddCreature(s_falcon))
		{
			s_falcon = null;
			return;
		}

		ApplySpawnSettings();
		MainConfig.falconHealth.SettingChanged += Humanoid_Awake_FalconHealth.OnHealthSettingChanged;
		// A falcon's level adds to its health
		MainConfig.levellingEnabled.SettingChanged += Humanoid_Awake_FalconHealth.OnHealthSettingChanged;
		MainConfig.killsPerLevel.SettingChanged += Humanoid_Awake_FalconHealth.OnHealthSettingChanged;
		MainConfig.maxLevel.SettingChanged += Humanoid_Awake_FalconHealth.OnHealthSettingChanged;
		MainConfig.healthPerLevel.SettingChanged += Humanoid_Awake_FalconHealth.OnHealthSettingChanged;
		MainConfig.tamingTime.SettingChanged += Tameable_Awake_FalconTaming.OnSettingChanged;
		MainConfig.breedingEnabled.SettingChanged += Tameable_Awake_FalconTaming.OnSettingChanged;
		MainConfig.breedingMaxNearby.SettingChanged += Tameable_Awake_FalconTaming.OnSettingChanged;
		MainConfig.pregnancyDuration.SettingChanged += Tameable_Awake_FalconTaming.OnSettingChanged;
		MainConfig.spawnEnabled.SettingChanged += OnSpawnSettingChanged;
		MainConfig.spawnChance.SettingChanged += OnSpawnSettingChanged;
		MainConfig.spawnInterval.SettingChanged += OnSpawnSettingChanged;
		MainConfig.spawnMaximum.SettingChanged += OnSpawnSettingChanged;
	}

	private const float SpawnRadiusMin = 20f;
	private const float SpawnRadiusMax = 40f;

	private static void OnSpawnSettingChanged(object sender, EventArgs e) => ApplySpawnSettings();

	// The game's spawn lists hold these same objects, so changes (including a server's values) apply straight away
	private static void ApplySpawnSettings()
	{
		foreach (SpawnSystem.SpawnData spawn in s_falcon.Spawns)
		{
			spawn.m_enabled = MainConfig.Enabled && MainConfig.spawnEnabled.Value;
			spawn.m_spawnChance = MainConfig.spawnChance.Value;
			spawn.m_spawnInterval = MainConfig.spawnInterval.Value;
			spawn.m_maxSpawned = MainConfig.spawnMaximum.Value;
			// Spawned this near a player (the game's own: 40 to 80 m), where they can be seen
			spawn.m_spawnRadiusMin = SpawnRadiusMin;
			spawn.m_spawnRadiusMax = SpawnRadiusMax;
		}
	}
}
