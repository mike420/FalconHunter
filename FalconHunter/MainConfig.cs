using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using Jotunn.Extensions;
using UnityEngine;

namespace FalconHunter;

internal static class MainConfig
{
	public static ConfigEntry<bool> modEnabled;

	/// <summary>
	/// The Enable Plugin setting: off, there are no wild spawns, nothing new to craft, build or buy, and no mount key,
	/// hunting, defending or HUD. The prefabs are always added: the game deletes every saved object whose prefab it doesn't know.
	/// </summary>
	internal static bool Enabled => modEnabled?.Value ?? true;
	public static ConfigEntry<float> falconHealth;
	public static ConfigEntry<KeyboardShortcut> mountKey;
	public static ConfigEntry<float> shoulderHoldTime;
	public static ConfigEntry<bool> autoHunt;
	public static ConfigEntry<float> huntDamage;
	public static ConfigEntry<float> huntRange;
	// The creatures (prefab names) the falcon can hunt, each with a setting to turn it on or off
	public static readonly string[] PreyNames = { "Boar", "Deer", "Neck", "Hare", "Greyling", "Greydwarf", "Deathsquito" };
	private static readonly Dictionary<string, ConfigEntry<bool>> huntPrey = new Dictionary<string, ConfigEntry<bool>>();
	public static ConfigEntry<bool> bringBackLoot;
	public static ConfigEntry<bool> huntAtNight;
	public static ConfigEntry<bool> huntInStorms;
	public static ConfigEntry<bool> defendEnabled;
	public static ConfigEntry<bool> levellingEnabled;
	public static ConfigEntry<int> killsPerLevel;
	public static ConfigEntry<int> maxLevel;
	public static ConfigEntry<float> damagePerLevel;
	public static ConfigEntry<float> healthPerLevel;
	public static ConfigEntry<float> rangePerLevel;
	public static ConfigEntry<bool> hudShow;
	public static ConfigEntry<float> hudPositionX;
	public static ConfigEntry<float> hudPositionY;
	// The falcon's sounds (prefab names), each with a volume setting
	private static readonly Dictionary<string, ConfigEntry<float>> soundVolume = new Dictionary<string, ConfigEntry<float>>();
	public static ConfigEntry<float> tamingTime;
	public static ConfigEntry<int> eggPrice;
	public static ConfigEntry<float> hatchTime;
	public static ConfigEntry<bool> breedingEnabled;
	public static ConfigEntry<int> breedingMaxNearby;
	public static ConfigEntry<float> pregnancyDuration;
	public static ConfigEntry<bool> spawnEnabled;
	public static ConfigEntry<float> spawnChance;
	public static ConfigEntry<int> spawnInterval;
	public static ConfigEntry<int> spawnMaximum;

	/// <summary>Whether the falcon hunts this creature (prefab name): one it can hunt, turned on in the settings.</summary>
	public static bool IsPrey(string prefabName)
	{
		return prefabName != null && huntPrey.TryGetValue(prefabName, out ConfigEntry<bool> entry) && entry.Value;
	}

	/// <summary>The volume (0 to 1) this falcon sound (prefab name) plays at.</summary>
	public static float SoundVolume(string soundName)
	{
		return soundName != null && soundVolume.TryGetValue(soundName, out ConfigEntry<float> entry) ? entry.Value / 100f : 1f;
	}

	public static void InitConfigs(ConfigFile config)
	{
		modEnabled = config.BindConfigInOrder("General Settings", "Enable Plugin", defaultValue: true, "Enable plugin.\n(A local setting, never synced from a server).\n", synced: false, sectionOrder: true, settingOrder: true);

		falconHealth = config.BindConfigInOrder("Falcon", "Health", defaultValue: 40f, "Health of a falcon, wild or tamed (one star; each star adds as much again, as for any creature). Falcons already in the world change too, keeping the same share of their health.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(10f, 1000f));

		mountKey = config.BindConfigInOrder("Falcon Perch", "Mount Key", defaultValue: new KeyboardShortcut(KeyCode.End), "Tap to send your falcon hunting (off your arm, or from wherever it is); hold to call it to your raised left arm, or to set it down when it is already there. Local setting.", synced: false, sectionOrder: true, settingOrder: true);
		shoulderHoldTime = config.BindConfigInOrder("Falcon Perch", "Hold Threshold", defaultValue: 0.4f, "Seconds to hold the mount key for it to count as a hold (a shorter press sends the falcon hunting). Local setting.", synced: false, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(0.2f, 1f));

		hudShow = config.BindConfigInOrder("Status HUD", "Show", defaultValue: true, "Shows a small panel with each falcon following you: its name, level, health and what it is doing. Local setting.", synced: false, sectionOrder: true, settingOrder: true);
		hudPositionX = config.BindConfigInOrder("Status HUD", "Position X", defaultValue: -1f, "Where the panel's top left corner is, across the screen (0: left edge, 1: right edge); below 0: under the minimap. You can also drag the panel while the Escape menu is open. Local setting.", synced: false, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(-1f, 1f));
		hudPositionY = config.BindConfigInOrder("Status HUD", "Position Y", defaultValue: -1f, "Where the panel's top left corner is, up the screen (0: bottom edge, 1: top edge); below 0: under the minimap. You can also drag the panel while the Escape menu is open. Local setting.", synced: false, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(-1f, 1f));
		// The old default place (by the left edge), never moved from: under the minimap, the new default
		if (Mathf.Approximately(hudPositionX.Value, 0.01f) && Mathf.Approximately(hudPositionY.Value, 0.7f))
		{
			hudPositionX.Value = -1f;
			hudPositionY.Value = -1f;
		}

		autoHunt = config.BindConfigInOrder("Hunting", "Auto Hunt", defaultValue: true, "A tamed falcon that follows you goes after any creature it hunts (those turned on below) within the hunt range by itself, then goes on following you.", synced: true, sectionOrder: true, settingOrder: true);
		huntDamage = config.BindConfigInOrder("Hunting", "Strike Damage", defaultValue: 10f, "Damage of each of the falcon's strikes (half as much again for each star). Boar, Deer, Hare and Deathsquito have 10 health, Neck 5, Greyling 20, Greydwarf 40.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(1f, 100f));
		huntRange = config.BindConfigInOrder("Hunting", "Hunt Range", defaultValue: 40f, "How far from you (metres) the falcon looks for creatures to hunt.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(10f, 100f));
		huntPrey.Clear();
		foreach (string prey in PreyNames)
		{
			huntPrey[prey] = config.BindConfigInOrder("Hunting", "Hunt " + prey, defaultValue: true, "The falcon hunts wild " + prey + " (sent hunting, or by itself while following you).", synced: true, sectionOrder: true, settingOrder: true);
		}
		bringBackLoot = config.BindConfigInOrder("Hunting", "Bring Back Loot", defaultValue: true, "The falcon picks up what each of its kills drops and brings it back to you: into your inventory when there is room, otherwise at your feet. Off: the loot stays where the kill fell.", synced: true, sectionOrder: true, settingOrder: true);
		huntAtNight = config.BindConfigInOrder("Hunting", "Hunt At Night", defaultValue: false, "The falcon hunts at night too. Off: it won't go hunting at night (sent off, or by itself), and a hunt still going when night falls ends, with the falcon coming back.", synced: true, sectionOrder: true, settingOrder: true);
		huntInStorms = config.BindConfigInOrder("Hunting", "Hunt In Storms", defaultValue: false, "The falcon hunts in storms (thunderstorms, snowstorms) too. Off: it won't go hunting in one, and a hunt still going when one starts ends, with the falcon coming back.", synced: true, sectionOrder: true, settingOrder: true);

		defendEnabled = config.BindConfigInOrder("Defend", "Defend Falconer", defaultValue: false, "A falcon that follows you, or sits on your arm, dives at any creature that hurts you, until it is dead or gets away, then goes back to following you (or back to your arm). It never attacks players or tamed creatures. Night and storms don't stop it.", synced: true, sectionOrder: true, settingOrder: true);

		levellingEnabled = config.BindConfigInOrder("Levelling", "Enabled", defaultValue: true, "A tamed falcon gains levels from its kills, each one making its strikes, health and hunt range a little greater (the settings below). Kills are counted even while this is off.", synced: true, sectionOrder: true, settingOrder: true);
		killsPerLevel = config.BindConfigInOrder("Levelling", "Kills Per Level", defaultValue: 5, "Kills for level 2; each level after takes that many more than the one before (5: level 2 at 5 kills, level 3 at 15, level 4 at 30, level 5 at 50).", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<int>(1, 100));
		maxLevel = config.BindConfigInOrder("Levelling", "Max Level", defaultValue: 10, "The highest level a falcon reaches.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<int>(1, 50));
		damagePerLevel = config.BindConfigInOrder("Levelling", "Damage Per Level", defaultValue: 10f, "Percent more strike damage for each level above 1.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(0f, 100f));
		healthPerLevel = config.BindConfigInOrder("Levelling", "Health Per Level", defaultValue: 10f, "Percent more health for each level above 1.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(0f, 100f));
		rangePerLevel = config.BindConfigInOrder("Levelling", "Range Per Level", defaultValue: 2f, "Metres added to the hunt range for each level above 1.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(0f, 10f));

		tamingTime = config.BindConfigInOrder("Taming", "Taming Time", defaultValue: 120f, "Seconds to tame a falcon while fed.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(30f, 600f));

		eggPrice = config.BindConfigInOrder("Egg", "Price", defaultValue: 50, "Coins a Falcon Egg costs from any trader (Haldor, Hildir, the Bog Witch).", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<int>(1, 1000));
		hatchTime = config.BindConfigInOrder("Egg", "Hatch Time", defaultValue: 120f, "Seconds for a falcon egg in a nesting box to hatch.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(10f, 600f));

		breedingEnabled = config.BindConfigInOrder("Breeding", "Enabled", defaultValue: false, "Allow tamed falcons to breed when fed and near a partner: they lay eggs that hatch into falcons with the parent's stars.", synced: true, sectionOrder: true, settingOrder: true);
		breedingMaxNearby = config.BindConfigInOrder("Breeding", "Max Nearby", defaultValue: 4, "Max falcons within range before breeding stops.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<int>(1, 20));
		pregnancyDuration = config.BindConfigInOrder("Breeding", "Pregnancy Duration", defaultValue: 600f, "Seconds of pregnancy before the falcon lays an egg.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(60f, 3600f));

		spawnEnabled = config.BindConfigInOrder("Wild Spawns", "Enabled", defaultValue: true, "Wild falcons spawn by day in the Meadows, Black Forest, Plains and Mistlands.", synced: true, sectionOrder: true, settingOrder: true);
		spawnChance = config.BindConfigInOrder("Wild Spawns", "Spawn Chance", defaultValue: 50f, "Percent chance of a spawn each time the game checks.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(0f, 100f));
		spawnInterval = config.BindConfigInOrder("Wild Spawns", "Spawn Interval", defaultValue: 150, "Seconds between spawn checks.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<int>(10, 3600));
		spawnMaximum = config.BindConfigInOrder("Wild Spawns", "Maximum", defaultValue: 4, "Max wild falcons near a player before spawning stops.", synced: true, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<int>(1, 20));

		soundVolume.Clear();
		foreach ((string sound, string key, string when) in new[]
		{
			("FH_SFX_Chirp", "Chirp Volume", "its chirps now and then, and its answer when you call it"),
			("FH_SFX_Squawk", "Squawk Volume", "its squawk when something alarms it"),
			("FH_SFX_Whistle", "Whistle Volume", "your whistle when you call it"),
			("FH_SFX_Hit", "Hit Volume", "its cry when it is hit"),
			("FH_SFX_Death", "Death Volume", "its cry when it dies"),
		})
		{
			soundVolume[sound] = config.BindConfigInOrder("Sounds", key, defaultValue: 100f, "Volume (percent) of the falcon's sounds: " + when + ". 0 silences it; the game's own sound effects volume applies on top. Local setting.", synced: false, sectionOrder: true, settingOrder: true, acceptableValues: new AcceptableValueRange<float>(0f, 100f));
		}

		// Decimal settings rounded (and kept in range) whichever editor sets them
		MagicMike.ModSettings.ConfigRounding.RoundAll(config);
		// (The panel's position to a finer step, as dragging it sets it to wherever it is let go)
		MagicMike.ModSettings.ConfigRounding.Round(hudPositionX, 3);
		MagicMike.ModSettings.ConfigRounding.Round(hudPositionY, 3);

		CarryOverOldSections(config);
	}

	// Sections that were renamed: the new name, and the names it had before
	private static readonly Dictionary<string, string[]> OldSections = new Dictionary<string, string[]>
	{
	};

	// Settings that were removed (section name without its number, setting): taken out of the config file
	private static readonly HashSet<(string Section, string Key)> RemovedSettings = new HashSet<(string, string)>
	{
	};

	/// <summary>
	/// Sections are numbered in the config file ("2 - Shape"), so adding or removing one renumbers those after it, and a setting
	/// saved under the old number would be left behind (orphaned) and go back to its default. A setting still at its default
	/// takes the value it had under its section's old number (or old name, from <see cref="OldSections"/>), and the old entry
	/// is removed from the file.
	/// </summary>
	private static void CarryOverOldSections(ConfigFile config)
	{
		Dictionary<ConfigDefinition, string> orphans;
		try
		{
			PropertyInfo property = typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			orphans = property?.GetValue(config) as Dictionary<ConfigDefinition, string>;
		}
		catch (System.Exception e)
		{
			Jotunn.Logger.LogWarning("[FalconHunter] Could not look for settings under old section names: " + e.Message);
			return;
		}
		if (orphans == null || orphans.Count == 0)
		{
			return;
		}

		int carried = 0, dropped = 0;
		HashSet<ConfigEntryBase> handled = new HashSet<ConfigEntryBase>();
		bool saveOnSet = config.SaveOnConfigSet;
		config.SaveOnConfigSet = false;
		try
		{
			// An earlier renumbering can leave the same setting under several old numbers; the highest is the latest
			foreach (ConfigDefinition old in orphans.Keys.OrderByDescending(d => SectionNumber(d.Section)).ToList())
			{
				string oldName = SectionName(old.Section);
				if (RemovedSettings.Contains((oldName, old.Key)))
				{
					orphans.Remove(old);
					dropped++;
					continue;
				}
				ConfigEntryBase entry = ((IDictionary<ConfigDefinition, ConfigEntryBase>)config).Values.FirstOrDefault(e => e.Definition.Key == old.Key && e.Definition.Section != old.Section
					&& (SectionName(e.Definition.Section) == oldName || OldSections.TryGetValue(SectionName(e.Definition.Section), out string[] before) && before.Contains(oldName)));
				if (entry == null)
				{
					continue;   // (not one of ours any more: left as it is)
				}
				if (handled.Add(entry) && Equals(entry.BoxedValue, entry.DefaultValue))
				{
					try
					{
						entry.SetSerializedValue(orphans[old]);
						carried++;
					}
					catch (System.Exception e)
					{
						Jotunn.Logger.LogWarning("[FalconHunter] Could not carry over " + old.Section + " / " + old.Key + ": " + e.Message);
					}
				}
				orphans.Remove(old);
				dropped++;
			}
		}
		finally
		{
			config.SaveOnConfigSet = saveOnSet;
		}
		if (dropped > 0)
		{
			config.Save();
			Jotunn.Logger.LogInfo("[FalconHunter] Tidied " + dropped + " old setting(s) out of the config file (" + carried + " carried over to their new section).");
		}
	}

	// A section's name without the number in front ("2 - Shape": Shape)
	private static string SectionName(string section) => Regex.Replace(section ?? "", @"^\d+\s*-\s*", "");

	private static int SectionNumber(string section)
	{
		Match match = Regex.Match(section ?? "", @"^(\d+)\s*-");
		return match.Success ? int.Parse(match.Groups[1].Value) : -1;
	}
}
