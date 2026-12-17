using System.Collections;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace FalconHunter;

public class ShoulderFalcon : MonoBehaviour
{
	private enum KeyState
	{
		Idle,
		Pressed,
		HeldTriggered
	}

	private static readonly HashSet<ShoulderFalcon> s_instances = new HashSet<ShoulderFalcon>();

	private Character m_falcon;

	private MonsterAI m_ai;

	private Rigidbody m_body;

	private CapsuleCollider m_collider;

	private ZNetView m_nview;

	private GameObject m_savedFollowTarget;

	private bool m_onShoulder;

	private int m_savedLayer;

	private const string ZDO_ON_SHOULDER = "FH_shoulder";

	private const string ZDO_SHOULDER_OWNER = "FH_shoulder_owner";

	private bool m_remoteOnShoulder;

	private Player m_remoteOwnerPlayer;

	private float m_autoMountTimer;

	private const float AutoMountMinInterval = 45f;

	private const float AutoMountChance = 0.25f;

	private const float AutoMountMaxDist = 2.5f;

	private const float MountRange = 5f;

	private float m_dismountCooldown;
	// On the arm, hungry, it eats from the player's inventory: checked this often (seconds)
	private const float ArmEatInterval = 2f;
	private float m_armEatTimer;
	private FalconNestPerch m_eater;

	private bool m_loggedKinematicReset;

	private bool m_loggedCharacterReset;

	// The mount key is read once a frame for all falcons: tap and hold go to the falcon under the
	// crosshair, the one on the arm, or the nearest one (OnTap, OnHold)
	private static KeyState s_keyState = KeyState.Idle;

	private static float s_keyDownTime;

	private static int s_inputFrame = -1;

	// The falcon launched from the arm goes hunting once it is clear of the arm
	private bool m_huntAfterDismount;

	// The falcon launched from the arm to defend the player goes after this creature once it is clear of the arm
	private ZDOID m_defendAfterDismount = ZDOID.None;

	// When this game last sent it to defend the player (a creature's every hit isn't another call)
	private float m_lastDefendCall = -100f;

	private const float DefendCallInterval = 2f;

	private bool m_mountTransition;

	private float m_mountTransitionTimer;

	private float m_mountTransitionDuration;

	private Vector3 m_mountStartOffset;

	private const float MountTransitionMinDuration = 0.3f;

	private const float MountTransitionMaxDuration = 1.2f;

	private const float MountArcHeight = 0.5f;

	private bool m_dismountTransition;

	private float m_dismountTransitionTimer;

	private Vector3 m_dismountStartPos;

	private Vector3 m_dismountTargetPos;

	private Quaternion m_dismountStartRot;

	private bool m_dismountToFlight;

	private const float DismountHopDuration = 0.6f;

	private const float DismountHopArcHeight = 0.4f;

	private const float DismountTakeoffDuration = 0.4f;

	private const float DismountTakeoffArcHeight = 0.5f;

	private bool m_summonedToShoulder;

	public static ShoulderFalcon MountedFalcon { get; private set; }

	public bool IsOnShoulder => m_onShoulder;

	// Seen on another player's arm (this client doesn't move it)
	public bool IsOnOtherPlayersArm => m_remoteOnShoulder;

	/// <summary>Every loaded falcon (tamed or not).</summary>
	internal static IEnumerable<ShoulderFalcon> All => s_instances;

	internal Character Falcon => m_falcon;

	internal ZNetView View => m_nview;

	internal static string GetKeyDisplayName()
	{
		return MainConfig.mountKey.Value.ToString();
	}

	private static bool GetButtonDown()
	{
		KeyboardShortcut shortcut = MainConfig.mountKey.Value;
		return shortcut.MainKey != KeyCode.None && UnityInput.Current.GetKeyDown(shortcut.MainKey) && ModifiersHeld(shortcut);
	}

	private static bool GetButton()
	{
		KeyboardShortcut shortcut = MainConfig.mountKey.Value;
		return shortcut.MainKey != KeyCode.None && UnityInput.Current.GetKey(shortcut.MainKey) && ModifiersHeld(shortcut);
	}

	// KeyboardShortcut's own checks fail while any other key (e.g. a movement key) is held, so only the modifiers are checked
	private static bool ModifiersHeld(KeyboardShortcut shortcut)
	{
		foreach (KeyCode modifier in shortcut.Modifiers)
		{
			if (!UnityInput.Current.GetKey(modifier))
			{
				return false;
			}
		}
		return true;
	}

	private void Awake()
	{
		m_falcon = GetComponent<Character>();
		m_ai = GetComponent<MonsterAI>();
		m_body = GetComponent<Rigidbody>();
		m_collider = GetComponent<CapsuleCollider>();
		m_nview = GetComponent<ZNetView>();
		m_autoMountTimer = UnityEngine.Random.Range(20f, 60f);
		// Saved (or unloaded) while on someone's arm: it is loaded standing on its own, so other players mustn't keep
		// showing it on that arm
		if (m_nview != null && m_nview.IsValid() && m_nview.IsOwner() && m_nview.GetZDO().GetBool(ZDO_ON_SHOULDER))
		{
			m_nview.GetZDO().Set(ZDO_ON_SHOULDER, value: false);
			m_nview.GetZDO().Set(ZDO_SHOULDER_OWNER, ZDOID.None);
		}
	}

	private void OnEnable()
	{
		s_instances.Add(this);
	}

	private void OnDisable()
	{
		s_instances.Remove(this);
	}

	private void Update()
	{
		if (m_nview != null && m_nview.IsValid() && !m_nview.IsOwner())
		{
			// Another game runs it now: a call to the arm from here no longer stands
			m_summonedToShoulder = false;
			SyncRemoteShoulder();
			ClaimIfFollowingLocalPlayer();
		}
		else
		{
			if (m_dismountTransition)
			{
				return;
			}
			if (m_onShoulder)
			{
				Player localPlayer = Player.m_localPlayer;
				if (localPlayer == null || localPlayer.IsDead())
				{
					Dismount();
				}
				else if (!FalconryGlove.IsWorn(localPlayer))
				{
					// The glove taken off: it flies off the bare arm (and follows on, in the air)
					Jotunn.Logger.LogDebug("[Shoulder] Falconry glove taken off: off the arm");
					m_huntAfterDismount = false;
					m_defendAfterDismount = ZDOID.None;
					Dismount(toFlight: true);
				}
				else
				{
					EatOnArm(localPlayer);
				}
			}
			else
			{
				ClearStaleArm();
				if (m_falcon == null || m_falcon.IsDead() || !m_falcon.IsTamed())
				{
					return;
				}
				if (m_dismountCooldown > 0f)
				{
					m_dismountCooldown -= Time.deltaTime;
				}
				Player localPlayer2 = Player.m_localPlayer;
				if (localPlayer2 == null)
				{
					return;
				}
				CheckSummonedArrival(localPlayer2);
				CheckAutoMount(localPlayer2);
			}
		}
	}

	// Run by this game and not on its player's arm, but still saved as on one: saved or unloaded there (Awake clears that
	// only when this game already runs it as it loads), or the player it sat on left the game
	private void ClearStaleArm()
	{
		if (m_nview != null && m_nview.IsValid() && m_nview.GetZDO().GetBool(ZDO_ON_SHOULDER))
		{
			m_nview.GetZDO().Set(ZDO_ON_SHOULDER, value: false);
			m_nview.GetZDO().Set(ZDO_SHOULDER_OWNER, ZDOID.None);
		}
	}

	// Hungry on the arm: it eats its food from the player's inventory (fed, and healed by the meal)
	private void EatOnArm(Player player)
	{
		m_armEatTimer -= Time.deltaTime;
		if (m_armEatTimer > 0f)
		{
			return;
		}
		m_armEatTimer = ArmEatInterval;
		if (m_eater == null)
		{
			m_eater = GetComponent<FalconNestPerch>();
		}
		m_eater?.EatFromInventory(player);
	}

	private void LateUpdate()
	{
		if (m_onShoulder)
		{
			UpdateShoulderPosition();
		}
		else if (m_dismountTransition)
		{
			UpdateDismountTransition();
		}
		else if (m_remoteOnShoulder)
		{
			UpdateRemoteShoulderPosition();
		}
	}

	/// <summary>The mount key, read once a frame (by the plugin): it works whichever game runs the falcons.</summary>
	internal static void TickInput()
	{
		Player player = Player.m_localPlayer;
		if (!MainConfig.Enabled)
		{
			s_keyState = KeyState.Idle;
			return;
		}
		if (player != null && !player.IsDead() && (s_instances.Count > 0 || s_keyState != KeyState.Idle))
		{
			HandleInput(player);
		}
	}

	/// <summary>
	/// The name of the player it follows ("" when it follows nobody). The game sets the follow target only in the game
	/// that runs the falcon (its owner), and saves the player's name for everyone, so other games read that.
	/// </summary>
	internal string GetFollowName()
	{
		if (m_nview != null && m_nview.IsValid() && !m_nview.IsOwner())
		{
			return m_nview.GetZDO().GetString(ZDOVars.s_follow);
		}
		Player follow = (m_ai != null && m_ai.m_follow != null) ? m_ai.m_follow.GetComponent<Player>() : null;
		return follow != null ? follow.GetPlayerName() : "";
	}

	// The nearest falcon this player can call
	private static ShoulderFalcon FindClosestCallable(Player player)
	{
		ShoulderFalcon result = null;
		float num = float.MaxValue;
		foreach (ShoulderFalcon s_instance in s_instances)
		{
			if (!s_instance.IsCallable(player))
			{
				continue;
			}
			float num2 = Vector3.Distance(s_instance.transform.position, player.transform.position);
			if (num2 < num)
			{
				num = num2;
				result = s_instance;
			}
		}
		return result;
	}

	// Tamed, follows this player or nobody (not someone else), and isn't on anyone's arm
	private bool IsCallable(Player player)
	{
		if (m_falcon == null || !m_falcon.IsTamed() || m_falcon.IsDead() || m_onShoulder || m_remoteOnShoulder || m_dismountTransition || m_dismountCooldown > 0f || m_ai == null)
		{
			return false;
		}
		string follow = GetFollowName();
		return string.IsNullOrEmpty(follow) || follow == player.GetPlayerName();
	}

	// The falcon under the crosshair (the game's own hover, up to 50 m), if this player can call it
	private static ShoulderFalcon FindHoveredCallable(Player player)
	{
		Character hovered = player.GetHoverCreature();
		ShoulderFalcon falcon = hovered != null ? hovered.GetComponent<ShoulderFalcon>() : null;
		return falcon != null && falcon.IsCallable(player) ? falcon : null;
	}

	// How often a falcon run by another game is checked for whether it follows this game's player
	private const float ClaimCheckInterval = 1f;
	private float m_claimTimer;

	/// <summary>
	/// A falcon following this game's player but run by another game (the game gives a creature to whichever game had it
	/// loaded first) is taken over by this one: then it flies round its player without the network's delay, its hunt's
	/// messages, level-ups and return to the arm reach its player, and the glove and food are checked on its player. Only
	/// while it is simply following: one hunting, fetching, defending or eating is left to finish in the game running it
	/// (taken over then, the hunt would end and what it carries fall).
	/// </summary>
	private void ClaimIfFollowingLocalPlayer()
	{
		m_claimTimer -= Time.deltaTime;
		if (m_claimTimer > 0f)
		{
			return;
		}
		m_claimTimer = ClaimCheckInterval;
		Player player = Player.m_localPlayer;
		if (player == null || player.IsDead() || m_falcon == null || m_falcon.IsDead() || !m_falcon.IsTamed() || m_remoteOnShoulder)
		{
			return;
		}
		ZDO zdo = m_nview.GetZDO();
		if (zdo.GetBool(ZDO_ON_SHOULDER) || zdo.GetString(ZDOVars.s_follow) != player.GetPlayerName()
			|| FalconFlightBehavior.GetState(m_nview) != FalconFlightBehavior.FalconState.Following)
		{
			return;
		}
		FalconNestPerch perch = GetComponent<FalconNestPerch>();
		if (perch != null && perch.IsPerched())
		{
			return;
		}
		Jotunn.Logger.LogDebug("[Shoulder] " + name + " follows " + player.GetPlayerName() + " but was run by another game: taken over by this one");
		TakeOwnership();
	}

	// This game runs a falcon its player commands, so the hunt's messages and the return to the arm are this player's
	private void TakeOwnership()
	{
		if (m_nview != null && m_nview.IsValid() && !m_nview.IsOwner())
		{
			m_nview.ClaimOwnership();
			// Who it follows as this game last knew it may be out of date (it changes only in the game running it): the
			// saved player instead
			if (m_ai != null)
			{
				string follow = m_nview.GetZDO().GetString(ZDOVars.s_follow);
				Player player = string.IsNullOrEmpty(follow) ? null : Player.GetAllPlayers().Find(p => p != null && p.GetPlayerName() == follow);
				m_ai.SetFollowTarget(player != null ? player.gameObject : null);
			}
		}
	}

	private static void EnsureFollow(ShoulderFalcon target, Player player)
	{
		target.TakeOwnership();
		// Called off a nesting box's perch
		target.GetComponent<FalconNestPerch>()?.Release();
		if (target.m_ai != null && target.m_ai.m_follow == null)
		{
			Tameable component = target.GetComponent<Tameable>();
			if (component != null)
			{
				component.Command(player, message: false);
				Jotunn.Logger.LogDebug("[Shoulder] Whistle overrides STAY → Follow (via Tameable.Command RPC)");
			}
			else
			{
				target.m_ai.m_follow = player.gameObject;
				Jotunn.Logger.LogWarning("[Shoulder] Whistle follow: no Tameable found, direct set (not synced)");
			}
		}
	}

	private static void HandleInput(Player player)
	{
		if (s_inputFrame == Time.frameCount)
		{
			return;
		}
		s_inputFrame = Time.frameCount;
		if (!((Character)player).TakeInput())
		{
			s_keyState = KeyState.Idle;
			return;
		}
		bool button = GetButton();
		if (GetButtonDown())
		{
			s_keyState = KeyState.Pressed;
			s_keyDownTime = Time.time;
		}
		float holdTime = MainConfig.shoulderHoldTime?.Value ?? 0.4f;
		if (s_keyState == KeyState.Pressed && button && Time.time - s_keyDownTime >= holdTime)
		{
			s_keyState = KeyState.HeldTriggered;
			OnHold(player);
		}
		else if (s_keyState == KeyState.Pressed && !button)
		{
			s_keyState = KeyState.Idle;
			OnTap(player);
		}
		else if (s_keyState == KeyState.HeldTriggered && !button)
		{
			s_keyState = KeyState.Idle;
		}
	}

	// Tap: off to hunt: the falcon under the crosshair, else the one on the arm, else the nearest (not at night or in a storm, unless the
	// settings allow it: the falcon stays where it is)
	private static void OnTap(Player player)
	{
		ShoulderFalcon falcon = FindHoveredCallable(player);
		if (falcon == null)
		{
			falcon = MountedFalcon != null ? MountedFalcon : FindClosestCallable(player);
		}
		if (falcon == null)
		{
			return;
		}
		string refusal = FalconWeather.Refusal();
		if (refusal != null)
		{
			Jotunn.Logger.LogDebug("[Shoulder] Tap: no hunting now (" + refusal + ")");
			FalconNames.Tell(player, falcon, refusal);
			return;
		}
		if (falcon == MountedFalcon)
		{
			Jotunn.Logger.LogDebug("[Shoulder] Tap: launch from the arm to hunt");
			falcon.LaunchToHunt(player);
			return;
		}
		FalconFlightBehavior flight = falcon.GetComponent<FalconFlightBehavior>();
		if (flight == null)
		{
			return;
		}
		Jotunn.Logger.LogDebug("[Shoulder] Tap: send hunting");
		// Sent hunting instead: an earlier call to the arm no longer stands, or it would be taken onto the arm mid-hunt
		falcon.m_summonedToShoulder = false;
		EnsureFollow(falcon, player);
		flight.CommandHunt();
		falcon.PlayCallSFX(falcon.transform.position, whistle: false);
		FalconNames.Tell(player, falcon, "hunt_go");
	}

	// Hold: set it down off the arm, or call a falcon to it (the one under the crosshair, else the nearest)
	private static void OnHold(Player player)
	{
		if (MountedFalcon != null)
		{
			MountedFalcon.m_huntAfterDismount = false;
			MountedFalcon.m_defendAfterDismount = ZDOID.None;
			// Onto the nearest aviary's free perch, at once; with none free (or no aviary), set down on the ground
			FalconAviary aviary = FalconAviary.FindFreePerch(player.transform.position, out int perch);
			if (aviary != null)
			{
				MountedFalcon.PerchInAviary(player, aviary, perch);
				return;
			}
			Jotunn.Logger.LogDebug("[Shoulder] Hold: set down (no aviary perch free)");
			MountedFalcon.Dismount(toFlight: false);
			return;
		}
		HandleLongPress(player);
	}

	// Off the arm and straight onto the aviary's perch (teleported there), where it waits, following nobody, until called
	private void PerchInAviary(Player player, FalconAviary aviary, int perch)
	{
		FalconNestPerch perched = GetComponent<FalconNestPerch>();
		if (perched == null)
		{
			Dismount(toFlight: false);
			return;
		}
		Jotunn.Logger.LogDebug($"[Shoulder] Hold: to {aviary.name}'s perch {perch}");
		// Off the arm at once (no hop down): its AI, physics and follow target back as they were before the arm
		Dismount(toFlight: false);
		FinalizeDismount();
		// It stays at the aviary: it follows nobody (as the game's own "stay" does)
		m_ai?.SetFollowTarget(null);
		if (m_nview != null && m_nview.IsValid() && m_nview.IsOwner())
		{
			m_nview.GetZDO().Set(ZDOVars.s_follow, "");
		}
		perched.PerchOn(aviary, perch);
		// (Its home spot is the aviary, should it be let go there: the aviary taken down)
		m_ai?.SetPatrolPoint();
		FalconNames.Tell(player, this, "aviary_go");
	}

	private void LaunchToHunt(Player player)
	{
		m_huntAfterDismount = true;
		m_defendAfterDismount = ZDOID.None;
		Dismount(toFlight: true);
		PlayCallSFX(base.transform.position, whistle: false);
		FalconNames.Tell(player, this, "hunt_go");
	}

	/// <summary>
	/// The local player was hurt by <paramref name="attacker"/>: each tamed falcon following them within its hunt range
	/// (and not already defending them) goes after it, off the arm if it sits there (the Defend Falconer setting).
	/// </summary>
	internal static void Defend(Player player, Character attacker)
	{
		if (!MainConfig.Enabled || !(MainConfig.defendEnabled?.Value ?? false) || player == null || player != Player.m_localPlayer || player.IsDead() || attacker == null)
		{
			return;
		}
		string playerName = player.GetPlayerName();
		foreach (ShoulderFalcon falcon in new List<ShoulderFalcon>(s_instances))
		{
			if (falcon == null || falcon.m_falcon == null || !falcon.m_falcon.IsTamed() || falcon.m_falcon.IsDead() || falcon.m_remoteOnShoulder || falcon.m_dismountTransition)
			{
				continue;
			}
			FalconFlightBehavior flight = falcon.GetComponent<FalconFlightBehavior>();
			FalconNestPerch perch = falcon.GetComponent<FalconNestPerch>();
			if (flight == null || (perch != null && perch.IsPerched()) || falcon.GetFollowName() != playerName || !flight.IsDefendTarget(attacker, player))
			{
				continue;
			}
			// Asked a moment ago, or at it already (as the game running it saved)
			if (Time.time - falcon.m_lastDefendCall < DefendCallInterval || FalconFlightBehavior.GetState(falcon.m_nview) == FalconFlightBehavior.FalconState.Defending)
			{
				continue;
			}
			if (!falcon.m_onShoulder && Vector3.Distance(falcon.transform.position, player.transform.position) > flight.HuntRange())
			{
				continue;
			}
			falcon.m_lastDefendCall = Time.time;
			Jotunn.Logger.LogDebug("[Shoulder] Defend " + playerName + " from " + attacker.name + (falcon.m_onShoulder ? " (off the arm)" : ""));
			if (falcon.m_onShoulder)
			{
				falcon.m_huntAfterDismount = false;
				falcon.m_defendAfterDismount = attacker.GetZDOID();
				falcon.Dismount(toFlight: true);
			}
			else
			{
				// Sent off instead: an earlier call to the arm no longer stands, or it would be taken onto the arm mid-fight
				falcon.m_summonedToShoulder = false;
				flight.CommandDefend(attacker, fromArm: false);
			}
			falcon.PlayCallSFX(falcon.transform.position, whistle: false);
			FalconNames.Tell(player, falcon, "defend");
		}
	}

	/// <summary>The falcon's chirp, heard in every game (a level gained).</summary>
	internal static void PlayChirp(Component falcon)
	{
		ShoulderFalcon shoulder = falcon != null ? falcon.GetComponent<ShoulderFalcon>() : null;
		if (shoulder != null)
		{
			shoulder.PlayCallSFX(shoulder.transform.position, whistle: false);
		}
	}

	private static void HandleLongPress(Player player)
	{
		if (MountedFalcon != null)
		{
			return;
		}
		ShoulderFalcon shoulderFalcon = FindHoveredCallable(player);
		if (shoulderFalcon == null)
		{
			shoulderFalcon = FindClosestCallable(player);
		}
		if (shoulderFalcon == null)
		{
			return;
		}
		// Only onto a gloved arm
		if (!FalconryGlove.IsWorn(player))
		{
			Jotunn.Logger.LogDebug("[Shoulder] Hold: no falconry glove worn, the falcon isn't called to the arm");
			FalconNames.Tell(player, shoulderFalcon, "need_glove");
			return;
		}
		// On a nesting box's perch: it takes off from it to come to the arm (rather than stepping off it)
		FalconNestPerch nestPerch = shoulderFalcon.GetComponent<FalconNestPerch>();
		bool wasPerched = nestPerch != null && nestPerch.IsPerched();
		EnsureFollow(shoulderFalcon, player);
		float num = Vector3.Distance(shoulderFalcon.transform.position, player.transform.position);
		if (num < MountRange)
		{
			shoulderFalcon.Mount();
		}
		else
		{
			FalconFlightBehavior component = shoulderFalcon.GetComponent<FalconFlightBehavior>();
			if (component != null)
			{
				if (wasPerched)
				{
					component.CommandTakeoff();
				}
				component.CommandLandNearby(toShoulder: true);
			}
			shoulderFalcon.m_summonedToShoulder = true;
		}
		shoulderFalcon.PlayCallSFX(shoulderFalcon.transform.position, whistle: true);
		FalconNames.Tell(player, shoulderFalcon, "call_arm");
	}

	/// <summary>After a hunt: back to the arm of the local player it follows (unless another falcon is already there).</summary>
	internal void ReturnToArm(Player player)
	{
		// (Without a glove on, it goes back to flying round the player instead)
		if (player != Player.m_localPlayer || MountedFalcon != null || m_onShoulder || !FalconryGlove.IsWorn(player))
		{
			return;
		}
		FalconFlightBehavior flight = GetComponent<FalconFlightBehavior>();
		if (flight == null)
		{
			return;
		}
		m_summonedToShoulder = true;
		flight.CommandLandNearby(toShoulder: true);
		Jotunn.Logger.LogDebug("[Shoulder] Back to the arm after the hunt");
	}

	private void CheckSummonedArrival(Player player)
	{
		if (!m_summonedToShoulder || m_onShoulder)
		{
			return;
		}
		// Another is on the arm, or it was told to stay meanwhile: the call no longer stands
		if (MountedFalcon != null || m_ai == null || m_ai.m_follow != player.gameObject)
		{
			m_summonedToShoulder = false;
			return;
		}
		// The glove taken off while it was on its way: the call no longer stands, and it flies round the player instead
		if (!FalconryGlove.IsWorn(player))
		{
			m_summonedToShoulder = false;
			GetComponent<FalconFlightBehavior>()?.CancelArmCall(player);
			Jotunn.Logger.LogDebug("[Shoulder] Call to the arm off: the falconry glove was taken off");
			return;
		}
		float num = Vector3.Distance(base.transform.position, player.transform.position);
		if (num < 10f)
		{
			m_summonedToShoulder = false;
			Mount();
			FalconNames.Tell(player, this, "perched");
		}
	}

	// The player's whistle (only when calling the falcon, not when sending it hunting), and the falcon's chirp in answer
	private void PlayCallSFX(Vector3 falconPosition, bool whistle)
	{
		ZNetScene instance = ZNetScene.instance;
		if (instance == null)
		{
			return;
		}
		Player localPlayer = Player.m_localPlayer;
		if (whistle && localPlayer != null)
		{
			GameObject prefab = instance.GetPrefab("FH_SFX_Whistle");
			if (prefab != null)
			{
				UnityEngine.Object.Instantiate(prefab, localPlayer.transform.position, Quaternion.identity);
			}
		}
		StartCoroutine(DelayedChirpResponse(falconPosition, 0.4f));
		if (m_nview != null && m_nview.IsValid())
		{
			m_nview.InvokeRPC(ZNetView.Everybody, "RPC_PlayWhistleSFX", whistle ? 1 : 2);
		}
	}

	private static IEnumerator DelayedChirpResponse(Vector3 position, float delay)
	{
		yield return new WaitForSeconds(delay);
		ZNetScene zns = ZNetScene.instance;
		if (!(zns == null))
		{
			GameObject chirp = zns.GetPrefab("FH_SFX_Chirp");
			if (chirp != null)
			{
				UnityEngine.Object.Instantiate(chirp, position, Quaternion.identity);
			}
		}
	}

	private void CheckAutoMount(Player player)
	{
		// Only onto the gloved arm of the player it follows (not someone else's, nor when told to stay)
		if (!MainConfig.Enabled || MountedFalcon != null || m_ai == null || m_ai.m_follow != player.gameObject || !FalconryGlove.IsWorn(player))
		{
			return;
		}
		m_autoMountTimer -= Time.deltaTime;
		if (!(m_autoMountTimer > 0f))
		{
			m_autoMountTimer = UnityEngine.Random.Range(AutoMountMinInterval, AutoMountMinInterval * 1.5f);
			float num = Vector3.Distance(base.transform.position, player.transform.position);
			if (!(num > AutoMountMaxDist) && (!(m_body != null) || !(m_body.linearVelocity.magnitude > 0.5f)) && !(player.GetVelocity().magnitude > 1f) && UnityEngine.Random.value < AutoMountChance)
			{
				Mount();
				string keyDisplayName = GetKeyDisplayName();
				((Character)player).Message(MessageHud.MessageType.TopLeft, "[" + keyDisplayName + "] " + FalconNames.Text(this, "perched"), 0, (Sprite)null);
			}
		}
	}

	private void Mount()
	{
		Player localPlayer = Player.m_localPlayer;
		if (localPlayer == null)
		{
			return;
		}
		Jotunn.Logger.LogDebug($"[Shoulder] Mount START - pos={base.transform.position}, isKinematic={m_body?.isKinematic}, useGravity={m_body?.useGravity}");
		// This client moves it while it is on the arm, so it has to be the owner
		TakeOwnership();
		// Off first: leaving follow flight switches the AI and gravity back on, which are switched off below
		FalconFlightBehavior flight = GetComponent<FalconFlightBehavior>();
		if (flight != null)
		{
			// Any loot it still carries goes to the player as it lands on their arm
			flight.HandOverLootTo(localPlayer);
			flight.enabled = false;
		}
		m_onShoulder = true;
		MountedFalcon = this;
		m_loggedKinematicReset = false;
		m_loggedCharacterReset = false;
		if (m_nview != null && m_nview.IsValid() && m_nview.IsOwner())
		{
			m_nview.GetZDO().Set(ZDO_ON_SHOULDER, value: true);
			ZNetView component = localPlayer.GetComponent<ZNetView>();
			if (component != null && component.IsValid())
			{
				m_nview.GetZDO().Set(ZDO_SHOULDER_OWNER, component.GetZDO().m_uid);
			}
		}
		if (m_ai != null)
		{
			m_savedFollowTarget = m_ai.m_follow;
			m_ai.enabled = false;
			Jotunn.Logger.LogDebug("[Shoulder] MonsterAI disabled (was following: " + (m_savedFollowTarget?.name ?? "null") + ")");
		}
		if (m_falcon != null)
		{
			m_falcon.m_flying = false;
			m_falcon.enabled = false;
			Jotunn.Logger.LogDebug("[Shoulder] Character component disabled");
		}
		if (m_body != null)
		{
			if (!m_body.isKinematic)
			{
				m_body.linearVelocity = Vector3.zero;
				m_body.angularVelocity = Vector3.zero;
			}
			m_body.isKinematic = true;
			m_body.useGravity = false;
			Jotunn.Logger.LogDebug($"[Shoulder] Rigidbody set kinematic - isKinematic={m_body.isKinematic}, useGravity={m_body.useGravity}");
		}
		if (m_collider != null)
		{
			m_collider.enabled = false;
			Jotunn.Logger.LogDebug("[Shoulder] CapsuleCollider disabled");
		}
		m_savedLayer = base.gameObject.layer;
		SetLayerRecursive(base.gameObject, LayerMask.NameToLayer("Ignore Raycast"));
		Jotunn.Logger.LogDebug($"[Shoulder] Layer changed from {m_savedLayer} to Ignore Raycast");
		m_mountStartOffset = base.transform.position - localPlayer.transform.position;
		m_mountTransitionTimer = 0f;
		float magnitude = m_mountStartOffset.magnitude;
		m_mountTransitionDuration = Mathf.Lerp(MountTransitionMinDuration, MountTransitionMaxDuration, Mathf.Clamp01(magnitude / 10f));
		m_mountTransition = true;
		Transform transform = base.transform.Find("Visual");
		if (transform != null)
		{
			Animator component3 = transform.GetComponent<Animator>();
			if (component3 != null)
			{
				component3.SetBool("flying", value: true);
				component3.SetFloat("forward_speed", 2f);
				// Flight plays its clips up to 3x as fast, and that code is off while it is on the arm: back to normal
				// speed, or it would fidget through its idle at that speed
				component3.SetFloat("anim_speed", 1f);
			}
		}
		Jotunn.Logger.LogDebug($"[Shoulder] Mount COMPLETE - pos={base.transform.position}, isKinematic={m_body?.isKinematic}, Character.enabled={m_falcon?.enabled}");
	}

	// Off the arm on its own (the player died, and so on): it flies off if the player is moving, otherwise hops down
	private void Dismount()
	{
		Player player = Player.m_localPlayer;
		m_huntAfterDismount = false;
		m_defendAfterDismount = ZDOID.None;
		Dismount(player != null && player.GetVelocity().magnitude > 1f);
	}

	private void Dismount(bool toFlight)
	{
		Jotunn.Logger.LogDebug($"[Shoulder] Dismount START - pos={base.transform.position}");
		Player localPlayer = Player.m_localPlayer;
		m_dismountToFlight = toFlight;
		m_onShoulder = false;
		MountedFalcon = null;
		m_dismountCooldown = 1f;
		m_summonedToShoulder = false;
		if (m_nview != null && m_nview.IsValid() && m_nview.IsOwner())
		{
			m_nview.GetZDO().Set(ZDO_ON_SHOULDER, value: false);
			m_nview.GetZDO().Set(ZDO_SHOULDER_OWNER, ZDOID.None);
		}
		m_dismountStartPos = base.transform.position;
		m_dismountStartRot = base.transform.rotation;
		if (m_dismountToFlight)
		{
			m_dismountTargetPos = ((localPlayer != null) ? (m_dismountStartPos + Vector3.up * 1.5f + localPlayer.transform.right * 1.5f + localPlayer.transform.forward * 0.5f) : (m_dismountStartPos + Vector3.up * 1.5f));
		}
		else
		{
			m_dismountTargetPos = (localPlayer != null) ? HopDownSpot(localPlayer.transform.position, localPlayer.transform.right) : HopDownSpot(base.transform.position, Vector3.right);
		}
		m_dismountTransitionTimer = 0f;
		m_dismountTransition = true;
		Transform transform = base.transform.Find("Visual");
		if (transform != null)
		{
			Animator component = transform.GetComponent<Animator>();
			if (component != null)
			{
				component.SetBool("flying", value: true);
				component.SetFloat("forward_speed", m_dismountToFlight ? 3f : 1f);
			}
		}
		Jotunn.Logger.LogDebug("[Shoulder] Dismount transition: " + (m_dismountToFlight ? "TAKEOFF" : "HOP"));
	}

	private static int s_groundMask;

	private static int GroundMask => s_groundMask != 0 ? s_groundMask : (s_groundMask = LayerMask.GetMask("Default", "static_solid", "terrain", "piece", "vehicle"));

	// Where it hops down to: beside the player (their right, else their left), on whatever is under it there (a floor,
	// a ship's deck, the ground), else at the player's own feet. Not the terrain's height, which is under any floor, at the
	// bottom of the sea, or far below a dungeon.
	private static Vector3 HopDownSpot(Vector3 feet, Vector3 right)
	{
		foreach (Vector3 side in new[] { right * 1.5f, -right * 1.5f })
		{
			if (Physics.Raycast(feet + side + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 3f, GroundMask, QueryTriggerInteraction.Ignore))
			{
				return hit.point;
			}
		}
		return feet;
	}

	private void UpdateDismountTransition()
	{
		Player localPlayer = Player.m_localPlayer;
		if (localPlayer == null || localPlayer.IsDead() || m_falcon == null || m_falcon.IsDead())
		{
			FinalizeDismount();
			return;
		}
		float num = (m_dismountToFlight ? DismountTakeoffDuration : DismountHopDuration);
		float num2 = (m_dismountToFlight ? DismountTakeoffArcHeight : DismountHopArcHeight);
		m_dismountTransitionTimer += Time.deltaTime;
		float num3 = Mathf.Clamp01(m_dismountTransitionTimer / num);
		float t = num3 * num3 * (3f - 2f * num3);
		float num4 = 4f * num3 * (1f - num3) * num2;
		Vector3 position = Vector3.Lerp(m_dismountStartPos, m_dismountTargetPos, t);
		position.y += num4;
		base.transform.position = position;
		Vector3 vector = m_dismountTargetPos - m_dismountStartPos;
		if (m_dismountToFlight)
		{
			vector.y *= 0.3f;
		}
		if (vector.sqrMagnitude > 0.01f)
		{
			Quaternion b = Quaternion.LookRotation(vector.normalized);
			base.transform.rotation = Quaternion.Slerp(m_dismountStartRot, b, t);
		}
		if (num3 >= 1f)
		{
			FinalizeDismount();
		}
	}

	private void FinalizeDismount()
	{
		m_dismountTransition = false;
		if (m_falcon != null)
		{
			m_falcon.enabled = true;
		}
		if (m_ai != null)
		{
			m_ai.enabled = true;
			m_ai.m_follow = m_savedFollowTarget;
		}
		if (m_body != null)
		{
			m_body.isKinematic = false;
			m_body.useGravity = true;
		}
		if (m_collider != null)
		{
			m_collider.enabled = true;
		}
		SetLayerRecursive(base.gameObject, m_savedLayer);
		FalconFlightBehavior component = GetComponent<FalconFlightBehavior>();
		if (component != null)
		{
			component.enabled = true;
		}
		if (m_dismountToFlight)
		{
			if (m_falcon != null)
			{
				m_falcon.m_flying = true;
			}
			if (m_body != null)
			{
				Player localPlayer = Player.m_localPlayer;
				Vector3 vector = ((localPlayer != null) ? (localPlayer.transform.forward * 0.5f + Vector3.up + localPlayer.transform.right * 0.3f).normalized : Vector3.up);
				float num = ((m_falcon != null) ? m_falcon.m_flySlowSpeed : 7f);
				m_body.linearVelocity = vector * num;
			}
			bool defending = false;
			if (component != null)
			{
				if (!m_defendAfterDismount.IsNone())
				{
					// Still there to defend against: after it (otherwise it just flies round the player)
					GameObject attacker = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(m_defendAfterDismount) : null;
					Character target = attacker != null ? attacker.GetComponent<Character>() : null;
					component.CommandTakeoff();
					if (target != null)
					{
						component.CommandDefend(target, fromArm: true);
						defending = true;
					}
				}
				else if (m_huntAfterDismount)
				{
					component.CommandHunt();
				}
				else
				{
					component.CommandTakeoff();
				}
			}
			Jotunn.Logger.LogDebug("[Shoulder] Dismount TAKEOFF complete — " + (defending ? "defending" : m_huntAfterDismount ? "hunting" : "entering orbit"));
			m_huntAfterDismount = false;
			m_defendAfterDismount = ZDOID.None;
			return;
		}
		if (m_falcon != null)
		{
			m_falcon.m_flying = false;
		}
		Transform transform = base.transform.Find("Visual");
		if (transform != null)
		{
			Animator component2 = transform.GetComponent<Animator>();
			if (component2 != null)
			{
				component2.SetBool("flying", value: false);
				component2.SetFloat("forward_speed", 0f);
			}
		}
		if (component != null)
		{
			component.SuppressTakeoff(UnityEngine.Random.Range(3f, 6f));
		}
		Jotunn.Logger.LogDebug("[Shoulder] Dismount HOP complete — grounded");
	}

	private void UpdateShoulderPosition()
	{
		Player localPlayer = Player.m_localPlayer;
		if (localPlayer == null || localPlayer.IsDead())
		{
			Dismount();
			return;
		}
		if (m_body != null && !m_body.isKinematic)
		{
			if (!m_loggedKinematicReset)
			{
				Jotunn.Logger.LogWarning("[Shoulder] Kinematic was reset by external system, re-applying.");
				m_loggedKinematicReset = true;
			}
			m_body.linearVelocity = Vector3.zero;
			m_body.angularVelocity = Vector3.zero;
			m_body.isKinematic = true;
			m_body.useGravity = false;
		}
		if (m_falcon != null && m_falcon.enabled)
		{
			if (!m_loggedCharacterReset)
			{
				Jotunn.Logger.LogWarning("[Shoulder] Character was re-enabled by external system, disabling.");
				m_loggedCharacterReset = true;
			}
			m_falcon.enabled = false;
		}
		Vector3 vector = ComputeShoulderPos(localPlayer);
		if (m_mountTransition)
		{
			m_mountTransitionTimer += Time.deltaTime;
			float num = Mathf.Clamp01(m_mountTransitionTimer / m_mountTransitionDuration);
			float t = num * num * (3f - 2f * num);
			float num2 = 4f * num * (1f - num) * MountArcHeight;
			Vector3 a = localPlayer.transform.position + m_mountStartOffset;
			Vector3 position = Vector3.Lerp(a, vector, t);
			position.y += num2;
			base.transform.position = position;
			base.transform.rotation = Quaternion.Slerp(base.transform.rotation, PerchRotation(localPlayer), t);
			if (!(num >= 1f))
			{
				return;
			}
			m_mountTransition = false;
			Transform transform = base.transform.Find("Visual");
			if (transform != null)
			{
				Animator component = transform.GetComponent<Animator>();
				if (component != null)
				{
					component.SetFloat("forward_speed", 0f);
					component.SetBool("flying", value: false);
				}
			}
		}
		else
		{
			base.transform.position = vector;
			base.transform.rotation = PerchRotation(localPlayer);
		}
	}

	// Turned sideways on the fist, facing to the player's right, across the chest (-90: out to the left, away from the body)
	internal const float PerchYaw = 90f;

	private static Quaternion PerchRotation(Player player)
	{
		return player.transform.rotation * Quaternion.Euler(0f, PerchYaw, 0f);
	}

	private Vector3 ComputeShoulderPos(Player player)
	{
		return ComputeShoulderPosForPlayer(player);
	}

	// On the player's raised left fist (FalconArm raises the arm while this is asked for, every frame)
	private Vector3 ComputeShoulderPosForPlayer(Player player)
	{
		return FalconArm.For(player).Perch();
	}

	private static Player FindPlayerByZDOID(ZDOID playerZDOID)
	{
		if (playerZDOID == ZDOID.None)
		{
			return null;
		}
		GameObject gameObject = ZNetScene.instance?.FindInstance(playerZDOID);
		if (gameObject != null)
		{
			return gameObject.GetComponent<Player>();
		}
		return null;
	}

	private void SyncRemoteShoulder()
	{
		if (m_nview == null || !m_nview.IsValid())
		{
			return;
		}
		bool flag = m_nview.GetZDO().GetBool(ZDO_ON_SHOULDER);
		ZDOID zDOID = m_nview.GetZDO().GetZDOID(ZDO_SHOULDER_OWNER);
		if (flag && !m_remoteOnShoulder)
		{
			m_remoteOwnerPlayer = FindPlayerByZDOID(zDOID);
			if (!(m_remoteOwnerPlayer != null))
			{
				return;
			}
			m_remoteOnShoulder = true;
			if (m_collider != null)
			{
				m_collider.enabled = false;
			}
			m_savedLayer = base.gameObject.layer;
			SetLayerRecursive(base.gameObject, LayerMask.NameToLayer("Ignore Raycast"));
			// Its physics isn't frozen here (another game runs it): the game's syncing sets its body's speed, which a
			// frozen (kinematic) body doesn't take, and keeps its gravity off; it is put on the arm every frame below
			Transform transform = base.transform.Find("Visual");
			if (transform != null)
			{
				Animator component = transform.GetComponent<Animator>();
				if (component != null)
				{
					component.SetBool("flying", value: false);
					component.SetFloat("forward_speed", 0f);
				}
			}
			Jotunn.Logger.LogDebug("[Shoulder] Remote mount: falcon on " + m_remoteOwnerPlayer.GetPlayerName() + "'s shoulder");
		}
		else if (!flag && m_remoteOnShoulder)
		{
			Jotunn.Logger.LogDebug("[Shoulder] Remote dismount");
			RemoteUnmount();
		}
	}

	private void UpdateRemoteShoulderPosition()
	{
		if (m_remoteOwnerPlayer == null || m_remoteOwnerPlayer.IsDead())
		{
			RemoteUnmount();
			return;
		}
		base.transform.position = ComputeShoulderPosForPlayer(m_remoteOwnerPlayer);
		base.transform.rotation = PerchRotation(m_remoteOwnerPlayer);
	}

	private void RemoteUnmount()
	{
		m_remoteOnShoulder = false;
		m_remoteOwnerPlayer = null;
		if (m_collider != null)
		{
			m_collider.enabled = true;
		}
		SetLayerRecursive(base.gameObject, m_savedLayer);
	}

	private static void SetLayerRecursive(GameObject go, int layer)
	{
		go.layer = layer;
		foreach (Transform item in go.transform)
		{
			SetLayerRecursive(item.gameObject, layer);
		}
	}

	private void OnDestroy()
	{
		if (m_remoteOnShoulder)
		{
			RemoteUnmount();
		}
		if (m_onShoulder)
		{
			if (m_falcon != null)
			{
				m_falcon.enabled = true;
			}
			if (m_collider != null)
			{
				m_collider.enabled = true;
			}
			if (m_body != null)
			{
				m_body.isKinematic = false;
				m_body.useGravity = true;
			}
			SetLayerRecursive(base.gameObject, m_savedLayer);
			m_onShoulder = false;
			if (MountedFalcon == this)
			{
				MountedFalcon = null;
			}
		}
		else if (m_dismountTransition)
		{
			m_dismountTransition = false;
			if (m_falcon != null)
			{
				m_falcon.enabled = true;
			}
			if (m_ai != null)
			{
				m_ai.enabled = true;
			}
			if (m_collider != null)
			{
				m_collider.enabled = true;
			}
			if (m_body != null)
			{
				m_body.isKinematic = false;
				m_body.useGravity = true;
			}
			SetLayerRecursive(base.gameObject, m_savedLayer);
		}
	}
}
