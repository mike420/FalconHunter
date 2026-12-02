using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FalconHunter;

public class FalconFlightBehavior : MonoBehaviour
{
	private enum FollowFlightState
	{
		Grounded,
		Approaching,
		Orbiting,
		Landing,
		Hunting
	}

	private enum HuntPhase
	{
		// Circling high over the player, looking for prey
		Searching,
		// Flying to a point above the prey
		Stalking,
		// Stooping on it
		Diving,
		// Climbing away after a strike (or a miss) before the next stoop
		Recovering
	}

	private static readonly HashSet<Character> s_followFlightCharacters = new HashSet<Character>();

	internal const string ZDO_FLIGHT_MODE = "FH_flightMode";

	private Character m_character;

	private MonsterAI m_monsterAI;

	private Rigidbody m_body;

	private Animator m_animator;

	private ZNetView m_nview;

	private float m_debugLogTimer;

	private const float DebugLogInterval = 5f;

	private float m_lastActualSpeed;

	private float m_smoothNormalizedSpeed;

	private float m_smoothTurnSpeed;

	private float m_smoothAnimSpeed = 1f;

	private float m_maxFlightSpeed = 8.75f;

	private bool m_flightSuppressed;

	private float m_flightSuppressionCheckTimer;

	private const float FlightSuppressionCheckInterval = 1f;

	// Tamed ground speeds (m/s), kept to what the walk animation's steps cover (its feet keep up to about 0.5 m/s), so
	// it walks like a bird instead of sliding along; it flies to go any distance. A wild falcon has the prefab's own.
	private const float TamedGroundSpeed = 0.4f;

	private const float TamedGroundRunSpeed = 0.5f;

	private bool m_tamedSettingsApplied;

	// The prefab's own speeds, put back if it stops being tamed
	private bool m_wildSpeedsSaved;

	private float m_wildSpeed, m_wildWalkSpeed, m_wildRunSpeed, m_wildFlySlowSpeed, m_wildFlyFastSpeed, m_wildFlyTurnSpeed, m_wildAcceleration;

	private FollowFlightState m_followState = FollowFlightState.Grounded;

	private bool m_isInFollowFlight;

	private RigidbodyInterpolation m_savedInterpolation;

	private float m_followFlightTimer;

	private float m_orbitAngle;

	private float m_playerStillTimer;

	private float m_landingSpiral;

	private bool m_summonedLanding;

	private bool m_nonOwnerFollowFlight;

	private const float OrbitRadius = 6f;

	private const float OrbitSpeed = 0.9f;

	private const float OrbitAltitudeBase = 7f;

	private const float OrbitAltitudeRipple = 1f;

	private const float OrbitAltitudeSweep = 2.5f;

	private const float OrbitAltitudeSweepSpeed = 0.18f;

	private const float PlayerStillThreshold = 12f;

	private const float LandingSpiralDuration = 4f;

	private const float PhysicsTurnFactor = 5f;

	private Vector3 m_prevForward;

	private float m_swoopTimer;

	private float m_swoopPhase;

	private const float SwoopInterval = 18f;

	private const float SwoopDuration = 4f;

	private const float SwoopDepth = 4f;

	private float m_consumeFixTimer = 5f;

	private bool m_consumeItemsFixed;

	private float m_followFlightDiagTimer;

	// Seconds it chases one animal before leaving it be and looking for another
	private const float HuntTimeout = 45f;
	// Seconds of finding nothing before the hunt is over
	private const float HuntGiveUpSearch = 4f;
	private const float HuntSearchRadius = 12f;
	private const float HuntSearchAltitude = 12f;
	// Height above the prey it waits at before stooping, and how close (across the ground) it gets first
	private const float StalkAltitude = 6f;
	private const float StoopDistance = 5f;
	private const float StrikeRange = 1.3f;
	private const float MaxDiveTime = 3f;
	private const float RecoverTime = 1.2f;
	// A kill is credited if the prey disappears this soon after a strike
	private const float KillCreditTime = 3f;
	// Seconds after a kill before it looks for the next prey
	private const float KillPause = 1f;

	private HuntPhase m_huntPhase;
	private Character m_huntTarget;
	private float m_huntTime;
	private float m_huntIdleTime;
	private float m_huntSearchTimer;
	private float m_huntPhaseTimer;
	private float m_lastStrikeTime = -100f;
	private bool m_huntStruckTarget;
	private int m_huntKills;
	// Prey it chased for the whole timeout without catching: left alone for a while
	private Character m_huntGaveUpOn;
	private float m_huntGaveUpUntil;
	private const float GaveUpMemory = 60f;
	// Sent by the player (it returns to the arm after) or started by itself while following (it goes on following)
	private bool m_huntCommanded;

	// Hunting by itself while it follows the player: how often it looks for prey, and the rest after a hunt (or
	// after being set down) before it hunts by itself again
	private const float AutoHuntCheckInterval = 1f;
	private const float AutoHuntCooldown = 15f;
	private const float AutoHuntAfterSetDown = 10f;
	private float m_autoHuntCheckTimer;
	private float m_autoHuntCooldown;

	// A wild falcon in the air that spots food on the ground (while hungry and not wary of anyone) flies down to it,
	// lands beside it and walks over to eat it, as the game's own eating only finds food a few metres away
	private const float FoodSpotRange = 20f;
	private const float FoodSpotInterval = 2f;
	// Seconds it tries to get down to the food before it gives up
	private const float FoodDiveTimeout = 15f;
	// It lands when this close to the food (across the ground) and this low above the ground
	private const float FoodLandDistance = 1.5f;
	private const float FoodLandHeight = 2f;
	// It flies down to a point this high above the food
	private const float FoodApproachHeight = 1f;
	private ItemDrop m_foodTarget;
	private float m_foodSpotTimer;
	private float m_foodDiveTime;

	private static string[] RequiredFoodItems => AddPrefabs.FoodItemNames;

	public static bool IsInFollowFlight(Character character)
	{
		return character != null && s_followFlightCharacters.Contains(character);
	}

	private void Awake()
	{
		CacheReferences();
		if (m_nview != null)
		{
			m_nview.Register<bool>("RPC_CommandLand", RPC_CommandLand);
			m_nview.Register("RPC_CommandTakeoff", RPC_CommandTakeoff);
			m_nview.Register("RPC_CommandHunt", RPC_CommandHunt);
			m_nview.Register<int>("RPC_PlayWhistleSFX", RPC_PlayWhistleSFX);
		}
		if (m_animator != null)
		{
			m_animator.SetFloat("anim_speed", 1f);
		}
		if (m_animator != null)
		{
			RuntimeAnimatorController runtimeAnimatorController = m_animator.runtimeAnimatorController;
			Jotunn.Logger.LogDebug("[FalconFlight] Animator DIAG: " + $"enabled={m_animator.enabled}, " + "controller=" + ((runtimeAnimatorController != null) ? runtimeAnimatorController.name : "NULL") + ", " + $"paramCount={m_animator.parameterCount}, " + $"layerCount={m_animator.layerCount}, " + $"isHuman={m_animator.isHuman}, " + $"hasAvatar={m_animator.avatar != null}, " + "avatarName=" + ((m_animator.avatar != null) ? m_animator.avatar.name : "NULL") + ", " + $"clipCount={((runtimeAnimatorController != null) ? runtimeAnimatorController.animationClips.Length : 0)}");
			if (runtimeAnimatorController != null && runtimeAnimatorController.animationClips.Length != 0)
			{
				AnimationClip[] animationClips = runtimeAnimatorController.animationClips;
				foreach (AnimationClip animationClip in animationClips)
				{
					Jotunn.Logger.LogDebug("[FalconFlight]   Clip: " + ((animationClip != null) ? animationClip.name : "NULL") + " " + $"length={((animationClip != null) ? animationClip.length : 0f):F2}s loop={animationClip != null && animationClip.isLooping}");
				}
			}
			else
			{
				Jotunn.Logger.LogWarning("[FalconFlight] Animator has NO controller or NO clips!");
			}
			AnimatorStateInfo currentAnimatorStateInfo = m_animator.GetCurrentAnimatorStateInfo(0);
			Jotunn.Logger.LogDebug("[FalconFlight] Animator state: " + $"hash={currentAnimatorStateInfo.fullPathHash}, length={currentAnimatorStateInfo.length:F2}, " + $"normalizedTime={currentAnimatorStateInfo.normalizedTime:F2}, speed={currentAnimatorStateInfo.speed:F2}");
		}
		else
		{
			Jotunn.Logger.LogWarning("[FalconFlight] NO Animator found on Visual child!");
		}
		Jotunn.Logger.LogDebug("[FalconFlight] Awake on " + base.gameObject.name + " - " + $"character={m_character != null}, monsterAI={m_monsterAI != null}, " + $"body={m_body != null}, animator={m_animator != null}");
	}

	private void OnEnable()
	{
		if (m_character == null)
		{
			CacheReferences();
		}
		m_smoothNormalizedSpeed = 0f;
		m_smoothAnimSpeed = 1f;
	}

	private void OnDisable()
	{
		LeaveFollowFlight();
		if (m_nonOwnerFollowFlight)
		{
			m_nonOwnerFollowFlight = false;
			if (m_monsterAI != null)
			{
				m_monsterAI.enabled = true;
			}
			if (m_body != null)
			{
				m_body.useGravity = true;
			}
		}
	}

	private void CacheReferences()
	{
		m_character = GetComponent<Character>();
		m_monsterAI = GetComponent<MonsterAI>();
		m_body = GetComponent<Rigidbody>();
		m_nview = GetComponent<ZNetView>();
		Transform transform = base.transform.Find("Visual");
		if (transform != null)
		{
			m_animator = transform.GetComponent<Animator>();
		}
		if (m_character != null && m_character.m_flySlowSpeed > 0f)
		{
			m_maxFlightSpeed = Mathf.Lerp(m_character.m_flySlowSpeed, m_character.m_flyFastSpeed, 0.25f);
		}
		if (m_character != null && !m_wildSpeedsSaved)
		{
			m_wildSpeedsSaved = true;
			m_wildSpeed = m_character.m_speed;
			m_wildWalkSpeed = m_character.m_walkSpeed;
			m_wildRunSpeed = m_character.m_runSpeed;
			m_wildFlySlowSpeed = m_character.m_flySlowSpeed;
			m_wildFlyFastSpeed = m_character.m_flyFastSpeed;
			m_wildFlyTurnSpeed = m_character.m_flyTurnSpeed;
			m_wildAcceleration = m_character.m_acceleration;
		}
	}

	private void TryFixConsumeItems()
	{
		if (m_consumeItemsFixed)
		{
			return;
		}
		m_consumeFixTimer -= Time.deltaTime;
		if (m_consumeFixTimer > 0f)
		{
			return;
		}
		m_consumeItemsFixed = true;
		if (m_monsterAI == null)
		{
			return;
		}
		ObjectDB instance = ObjectDB.instance;
		if (instance == null)
		{
			Jotunn.Logger.LogError("[FalconFlight] ObjectDB not available yet!");
			m_consumeItemsFixed = false;
			m_consumeFixTimer = 3f;
			return;
		}
		if (m_monsterAI.m_consumeItems == null)
		{
			m_monsterAI.m_consumeItems = new List<ItemDrop>();
		}
		string text = "";
		foreach (ItemDrop consumeItem in m_monsterAI.m_consumeItems)
		{
			text = text + ((consumeItem != null) ? consumeItem.name : "null") + ", ";
		}
		Jotunn.Logger.LogDebug($"[FalconFlight] ConsumeItems before fix ({m_monsterAI.m_consumeItems.Count}): [{text}]");
		HashSet<string> hashSet = new HashSet<string>();
		foreach (ItemDrop consumeItem2 in m_monsterAI.m_consumeItems)
		{
			if (consumeItem2 != null)
			{
				hashSet.Add(consumeItem2.name);
			}
		}
		int num = 0;
		string[] requiredFoodItems = RequiredFoodItems;
		foreach (string text2 in requiredFoodItems)
		{
			if (hashSet.Contains(text2))
			{
				continue;
			}
			GameObject itemPrefab = instance.GetItemPrefab(text2);
			if (itemPrefab == null)
			{
				int stableHashCode = text2.GetStableHashCode();
				itemPrefab = instance.GetItemPrefab(stableHashCode);
				if (itemPrefab != null)
				{
					Jotunn.Logger.LogDebug("[FalconFlight] Found '" + text2 + "' via hash lookup (actual name: " + itemPrefab.name + ")");
				}
			}
			if (itemPrefab != null)
			{
				ItemDrop component = itemPrefab.GetComponent<ItemDrop>();
				if (component != null)
				{
					m_monsterAI.m_consumeItems.Add(component);
					num++;
					Jotunn.Logger.LogDebug("[FalconFlight] Added missing consume item: " + text2 + " (prefab=" + itemPrefab.name + ")");
				}
				else
				{
					Jotunn.Logger.LogWarning("[FalconFlight] No ItemDrop on prefab: " + text2);
				}
			}
			else
			{
				Jotunn.Logger.LogWarning("[FalconFlight] Food prefab NOT FOUND: '" + text2 + "'");
			}
		}
		string text3 = "";
		foreach (ItemDrop consumeItem3 in m_monsterAI.m_consumeItems)
		{
			text3 = text3 + ((consumeItem3 != null) ? consumeItem3.name : "null") + ", ";
		}
		Jotunn.Logger.LogDebug($"[FalconFlight] ConsumeItems after fix ({m_monsterAI.m_consumeItems.Count}, added {num}): [{text3}]");
	}

	private void PeriodicDebugLog()
	{
		m_debugLogTimer -= Time.deltaTime;
		if (m_debugLogTimer > 0f)
		{
			return;
		}
		m_debugLogTimer = DebugLogInterval;
		string text = (IsCharacterFlying() ? "FLYING" : "GROUND");
		float num = (m_isInFollowFlight ? m_lastActualSpeed : ((m_body != null) ? m_body.linearVelocity.magnitude : 0f));
		string text2 = "no AI";
		if (m_monsterAI != null)
		{
			Tameable component = GetComponent<Tameable>();
			bool flag = component != null && component.m_character != null && component.m_character.IsTamed();
			bool flag2 = component != null && component.IsHungry();
			int num2 = ((m_monsterAI.m_consumeItems != null) ? m_monsterAI.m_consumeItems.Count : (-1));
			string text3 = "none";
			if (m_monsterAI.m_consumeItems != null && m_monsterAI.m_consumeItems.Count > 0)
			{
				int mask = LayerMask.GetMask("item");
				Collider[] array = Physics.OverlapSphere(base.transform.position, m_monsterAI.m_consumeSearchRange, mask);
				float num3 = float.MaxValue;
				string arg = "";
				Collider[] array2 = array;
				foreach (Collider collider in array2)
				{
					if (collider.attachedRigidbody == null)
					{
						continue;
					}
					ItemDrop component2 = collider.attachedRigidbody.GetComponent<ItemDrop>();
					if (component2 == null)
					{
						continue;
					}
					float num4 = Vector3.Distance(base.transform.position, component2.transform.position);
					if (!(num4 < num3))
					{
						continue;
					}
					foreach (ItemDrop consumeItem in m_monsterAI.m_consumeItems)
					{
						if (consumeItem != null && component2.m_itemData.m_shared.m_name == consumeItem.m_itemData.m_shared.m_name)
						{
							num3 = num4;
							arg = component2.name;
							break;
						}
					}
				}
				if (num3 < float.MaxValue)
				{
					text3 = $"{arg} at {num3:F1}m";
				}
			}
			float num5 = -1f;
			if (Player.m_localPlayer != null)
			{
				num5 = Vector3.Distance(base.transform.position, Player.m_localPlayer.transform.position);
			}
			string text4 = "idle";
			if (m_monsterAI.m_consumeTarget != null)
			{
				text4 = "eating:" + m_monsterAI.m_consumeTarget.name;
			}
			string text5 = (flag ? $", followFlight={m_followState}" : "");
			text2 = $"alerted={m_monsterAI.IsAlerted()}, " + $"playerDist={num5:F1}m, " + $"consumeItems={num2}, " + "consume=" + text4 + ", " + $"tamed={flag}, hungry={flag2}, " + "nearbyFood=" + text3 + text5;
		}
		string text6 = "";
		if (m_body != null)
		{
			float num6 = ((ZoneSystem.instance != null) ? ZoneSystem.instance.GetGroundHeight(base.transform.position) : 0f);
			float num7 = base.transform.position.y - num6;
			text6 = $", alt={base.transform.position.y:F1} (ground+{num7:F1}), velY={m_body.linearVelocity.y:F2}";
			if (m_isInFollowFlight && Player.m_localPlayer != null)
			{
				float num8 = base.transform.position.y - Player.m_localPlayer.transform.position.y;
				text6 += $", player+{num8:F1}";
			}
		}
		Jotunn.Logger.LogDebug("[FalconFlight] " + base.gameObject.name + ": state=" + text + ", " + $"speed={num:F1}m/s{text6}, " + "AI[" + text2 + "]");
	}

	private void Update()
	{
		if (!(m_character == null) && (!(m_nview != null) || m_nview.IsValid()))
		{
			if (m_nview != null && !m_nview.IsOwner())
			{
				// Another game runs it now: this one's flying of it ends (that game's flight mode is shown instead)
				if (m_isInFollowFlight)
				{
					LeaveFollowFlight();
				}
				SyncNonOwnerFlightMode();
				return;
			}
			RestoreAfterNonOwnerFlight();
			ManageFlightSuppression();
			ManageConsumeForFlight();
			ManageWildFoodSpotting();
			ManageTamedFollowFlight();
			UpdateFollowFlightAngle();
			OrientTowardOwner();
			TryFixConsumeItems();
			PeriodicDebugLog();
		}
	}

	private void LateUpdate()
	{
		if (!(m_character == null) && (!(m_nview != null) || m_nview.IsValid()) && (!(m_nview != null) || m_nview.IsOwner()))
		{
			ApplyFollowFlightPhysics();
			UpdateTurnSpeed();
			UpdateNormalizedSpeed();
			UpdateAnimSpeed();
			if (m_body != null)
			{
				m_lastActualSpeed = m_body.linearVelocity.magnitude;
			}
		}
	}

	private void UpdateTurnSpeed()
	{
		if (m_animator == null)
		{
			return;
		}
		Vector3 forward = base.transform.forward;
		float deltaTime = Time.deltaTime;
		if (IsCharacterFlying())
		{
			if (m_prevForward.sqrMagnitude > 0.01f && deltaTime > 0.001f)
			{
				float num = Vector3.SignedAngle(m_prevForward, forward, Vector3.up);
				float num2 = num / deltaTime;
				if (Mathf.Abs(num2) < 2f)
				{
					num2 = 0f;
				}
				float b = Mathf.Clamp(num2 / m_character.m_flyTurnSpeed, -1f, 1f);
				m_smoothTurnSpeed = Mathf.Lerp(m_smoothTurnSpeed, b, 3f * deltaTime);
			}
			else
			{
				m_smoothTurnSpeed = Mathf.Lerp(m_smoothTurnSpeed, 0f, 3f * deltaTime);
			}
			m_animator.SetFloat("turn_speed", m_smoothTurnSpeed);
		}
		else
		{
			m_smoothTurnSpeed = Mathf.Lerp(m_smoothTurnSpeed, 0f, 4f * deltaTime);
			m_animator.SetFloat("turn_speed", m_smoothTurnSpeed);
		}
		m_prevForward = forward;
	}

	private void UpdateNormalizedSpeed()
	{
		if (!(m_animator == null))
		{
			if (IsCharacterFlying())
			{
				float num = ((m_body != null) ? m_body.linearVelocity.magnitude : 0f);
				float a = Mathf.Clamp01(num / m_maxFlightSpeed);
				float b = (m_isInFollowFlight ? 0.35f : 0.25f);
				a = Mathf.Max(a, b);
				m_smoothNormalizedSpeed = Mathf.Lerp(m_smoothNormalizedSpeed, a, 5f * Time.deltaTime);
			}
			else
			{
				m_smoothNormalizedSpeed = Mathf.Lerp(m_smoothNormalizedSpeed, 0f, 3f * Time.deltaTime);
			}
			m_animator.SetFloat("normalized_speed", m_smoothNormalizedSpeed);
		}
	}

	private void UpdateAnimSpeed()
	{
		if (!(m_animator == null))
		{
			float b;
			if (IsCharacterFlying())
			{
				b = Mathf.Lerp(1.5f, 3f, m_smoothNormalizedSpeed);
			}
			else
			{
				// The walk already plays at the speed that matches forward_speed
				b = 1f;
			}
			m_smoothAnimSpeed = Mathf.Lerp(m_smoothAnimSpeed, b, 3f * Time.deltaTime);
			m_animator.SetFloat("anim_speed", m_smoothAnimSpeed);
		}
	}

	private void ApplyFollowFlightPhysics()
	{
		if (!m_isInFollowFlight || !IsCharacterFlying() || m_body == null || m_character == null)
		{
			return;
		}
		Player followPlayer = GetFollowPlayer();
		if (followPlayer == null)
		{
			return;
		}
		float deltaTime = Time.deltaTime;
		if (deltaTime < 0.0001f)
		{
			return;
		}
		Vector3 vector = ComputeDesiredVelocity(followPlayer);
		Vector3 linearVelocity = m_body.linearVelocity;
		float maxDelta = 20f * deltaTime;
		float maxDelta2 = 15f * deltaTime;
		Vector3 linearVelocity2 = default(Vector3);
		linearVelocity2.x = Mathf.MoveTowards(linearVelocity.x, vector.x, maxDelta);
		linearVelocity2.z = Mathf.MoveTowards(linearVelocity.z, vector.z, maxDelta);
		linearVelocity2.y = Mathf.MoveTowards(linearVelocity.y, vector.y, maxDelta2);
		m_body.linearVelocity = linearVelocity2;
		Vector3 linearVelocity3 = m_body.linearVelocity;
		if (linearVelocity3.sqrMagnitude > 0.25f)
		{
			Vector3 vector2 = linearVelocity3;
			vector2.y *= 0.3f;
			if (vector2.sqrMagnitude > 0.01f)
			{
				Quaternion b = Quaternion.LookRotation(vector2.normalized);
				m_body.MoveRotation(Quaternion.Slerp(m_body.rotation, b, PhysicsTurnFactor * deltaTime));
			}
		}
		if (m_animator != null)
		{
			float magnitude = m_body.linearVelocity.magnitude;
			m_animator.SetFloat("forward_speed", magnitude);
			m_animator.SetBool("flying", value: true);
		}
		m_character.m_moveDir = Vector3.zero;
		m_character.m_lookDir = base.transform.forward;
	}

	private Vector3 ComputeDesiredVelocity(Player player)
	{
		Vector3 position = player.transform.position;
		float flyFastSpeed = m_character.m_flyFastSpeed;
		float flySlowSpeed = m_character.m_flySlowSpeed;
		switch (m_followState)
		{
		case FollowFlightState.Approaching:
		{
			float y2 = OrbitAltitudeBase + Mathf.Sin(Time.time * OrbitAltitudeSweepSpeed) * OrbitAltitudeSweep;
			Vector3 vector6 = position + new Vector3(Mathf.Sin(m_orbitAngle) * OrbitRadius, y2, Mathf.Cos(m_orbitAngle) * OrbitRadius);
			Vector3 vector7 = vector6 - base.transform.position;
			float magnitude3 = vector7.magnitude;
			float num12 = Mathf.Lerp(flySlowSpeed, flyFastSpeed, Mathf.Clamp01(magnitude3 / 10f));
			return (magnitude3 > 0.5f) ? (vector7.normalized * num12) : (vector7 * 2f);
		}
		case FollowFlightState.Orbiting:
		{
			Vector3 vector3 = new Vector3(base.transform.position.x - position.x, 0f, base.transform.position.z - position.z);
			float magnitude2 = vector3.magnitude;
			Vector3 vector4 = ((magnitude2 > 0.1f) ? (vector3 / magnitude2) : Vector3.forward);
			Vector3 vector5 = new Vector3(0f - vector4.z, 0f, vector4.x);
			float num4 = 1f + 0.3f * Mathf.Sin(m_orbitAngle * 2f);
			float num5 = OrbitRadius * OrbitSpeed * num4;
			Vector3 result = vector5 * num5;
			float num6 = magnitude2 - OrbitRadius;
			result -= vector4 * Mathf.Clamp(num6 * 2f, 0f - flyFastSpeed, flyFastSpeed);
			float num7 = Mathf.Sin(m_orbitAngle * 0.5f) * OrbitAltitudeRipple;
			float num8 = Mathf.Sin(Time.time * OrbitAltitudeSweepSpeed) * OrbitAltitudeSweep;
			float num9 = 0f;
			if (m_swoopPhase > 0f)
			{
				num9 = -SwoopDepth * Mathf.Sin(m_swoopPhase * Mathf.PI);
			}
			float num10 = position.y + OrbitAltitudeBase + num7 + num8 + num9;
			float num11 = num10 - base.transform.position.y;
			result.y = Mathf.Clamp(num11 * 3f, 0f - flySlowSpeed, flySlowSpeed);
			return result;
		}
		case FollowFlightState.Landing:
		{
			float num = Mathf.Lerp(OrbitRadius * 0.8f, 2f, m_landingSpiral);
			float a = OrbitAltitudeBase + Mathf.Sin(Time.time * OrbitAltitudeSweepSpeed) * OrbitAltitudeSweep;
			float y = Mathf.Lerp(a, 1.5f, m_landingSpiral * m_landingSpiral);
			Vector3 vector = position + new Vector3(Mathf.Sin(m_orbitAngle) * num, y, Mathf.Cos(m_orbitAngle) * num);
			float num2 = ((ZoneSystem.instance != null) ? ZoneSystem.instance.GetGroundHeight(vector) : 0f);
			vector.y = Mathf.Max(vector.y, num2 + 1.5f);
			Vector3 vector2 = vector - base.transform.position;
			float magnitude = vector2.magnitude;
			float num3 = Mathf.Lerp(1f, flySlowSpeed, Mathf.Clamp01(magnitude / 4f));
			return (magnitude > 0.1f) ? (vector2.normalized * num3) : Vector3.zero;
		}
		case FollowFlightState.Hunting:
			return ComputeHuntVelocity(position, flySlowSpeed, flyFastSpeed);
		default:
			return Vector3.zero;
		}
	}

	private void UpdateFollowFlightAngle()
	{
		if (!m_isInFollowFlight)
		{
			return;
		}
		switch (m_followState)
		{
		case FollowFlightState.Orbiting:
			m_orbitAngle += OrbitSpeed * Time.deltaTime;
			if (m_swoopPhase > 0f)
			{
				m_swoopPhase += Time.deltaTime / SwoopDuration;
				if (m_swoopPhase >= 1f)
				{
					m_swoopPhase = 0f;
				}
				break;
			}
			m_swoopTimer -= Time.deltaTime;
			if (m_swoopTimer <= 0f)
			{
				m_swoopPhase = 0.01f;
				m_swoopTimer = SwoopInterval + UnityEngine.Random.Range(-4f, 6f);
			}
			break;
		case FollowFlightState.Hunting:
			m_orbitAngle += 0.6f * Time.deltaTime;
			break;
		case FollowFlightState.Landing:
		{
			float num = 1f - m_landingSpiral * m_landingSpiral;
			m_orbitAngle += 1.17f * num * Time.deltaTime;
			break;
		}
		}
	}

	private void ManageFlightSuppression()
	{
		if (m_monsterAI == null)
		{
			return;
		}
		m_flightSuppressionCheckTimer -= Time.deltaTime;
		if (m_flightSuppressionCheckTimer > 0f)
		{
			return;
		}
		m_flightSuppressionCheckTimer = FlightSuppressionCheckInterval;
		Character character = m_character ?? GetComponent<Character>();
		if (character != null && character.IsTamed())
		{
			if (!m_tamedSettingsApplied)
			{
				m_tamedSettingsApplied = true;
				m_monsterAI.m_fleeIfNotAlerted = false;
				m_monsterAI.m_fleeIfLowHealth = 0f;
				m_flightSuppressed = false;
				m_character.m_speed = TamedGroundSpeed;
				m_character.m_walkSpeed = TamedGroundSpeed;
				m_character.m_runSpeed = TamedGroundRunSpeed;
				m_character.m_flySlowSpeed = 7f;
				m_character.m_flyFastSpeed = 14f;
				m_character.m_flyTurnSpeed = 12f;
				m_character.m_acceleration = 3f;
				m_maxFlightSpeed = Mathf.Lerp(m_character.m_flySlowSpeed, m_character.m_flyFastSpeed, 0.25f);
				Jotunn.Logger.LogDebug($"[FalconFlight] {base.gameObject.name}: TAMED! Speeds boosted (ground={TamedGroundSpeed}/{TamedGroundRunSpeed}, fly=7/14, turn=12, accel=3, maxFlight={m_maxFlightSpeed:F1})");
			}
			if (m_isInFollowFlight)
			{
				return;
			}
			if (m_monsterAI.m_follow == null)
			{
				m_monsterAI.m_randomFly = false;
				m_monsterAI.m_randomMoveRange = 0f;
				if (IsCharacterFlying())
				{
					m_character.m_flying = false;
				}
			}
			else
			{
				m_monsterAI.m_randomFly = true;
			}
			return;
		}
		if (m_tamedSettingsApplied && m_wildSpeedsSaved)
		{
			m_tamedSettingsApplied = false;
			m_character.m_speed = m_wildSpeed;
			m_character.m_walkSpeed = m_wildWalkSpeed;
			m_character.m_runSpeed = m_wildRunSpeed;
			m_character.m_flySlowSpeed = m_wildFlySlowSpeed;
			m_character.m_flyFastSpeed = m_wildFlyFastSpeed;
			m_character.m_flyTurnSpeed = m_wildFlyTurnSpeed;
			m_character.m_acceleration = m_wildAcceleration;
			m_maxFlightSpeed = Mathf.Lerp(m_wildFlySlowSpeed, m_wildFlyFastSpeed, 0.25f);
			Jotunn.Logger.LogDebug($"[FalconFlight] {base.gameObject.name}: no longer tamed, prefab speeds back");
		}
		bool flag = false;
		string text = "";
		Tameable component = GetComponent<Tameable>();
		if (component != null)
		{
			float num = Mathf.Clamp01(component.GetTameness());
			if (num > 0f)
			{
				flag = true;
				text = $"taming in progress ({num * 100f:F0}%)";
			}
		}
		if (!flag && m_monsterAI.m_consumeItems != null && m_monsterAI.m_consumeItems.Count > 0)
		{
			float radius = m_monsterAI.m_consumeRange * 2f;
			int mask = LayerMask.GetMask("item");
			Collider[] array = Physics.OverlapSphere(base.transform.position, radius, mask);
			Collider[] array2 = array;
			foreach (Collider collider in array2)
			{
				if (collider.attachedRigidbody == null)
				{
					continue;
				}
				ItemDrop component2 = collider.attachedRigidbody.GetComponent<ItemDrop>();
				if (component2 == null)
				{
					continue;
				}
				foreach (ItemDrop consumeItem in m_monsterAI.m_consumeItems)
				{
					if (consumeItem != null && component2.m_itemData.m_shared.m_name == consumeItem.m_itemData.m_shared.m_name)
					{
						flag = true;
						text = "food nearby (" + component2.name + ")";
						break;
					}
				}
				if (flag)
				{
					break;
				}
			}
		}
		if (flag && !m_flightSuppressed)
		{
			m_monsterAI.m_randomFly = false;
			m_flightSuppressed = true;
			Jotunn.Logger.LogDebug("[FalconFlight] " + base.gameObject.name + ": Flight SUPPRESSED (" + text + ") - staying grounded");
		}
		else if (!flag && m_flightSuppressed)
		{
			m_monsterAI.m_randomFly = true;
			m_flightSuppressed = false;
			Jotunn.Logger.LogDebug("[FalconFlight] " + base.gameObject.name + ": Flight RESTORED - no food nearby, not fleeing");
		}
	}

	private void ManageConsumeForFlight()
	{
		if (!(m_monsterAI == null) && !(m_character == null) && !m_character.IsTamed())
		{
			if (IsCharacterFlying())
			{
				m_monsterAI.m_consumeSearchInterval = 999f;
			}
			else
			{
				m_monsterAI.m_consumeSearchInterval = 2f;
			}
		}
	}

	private void ManageWildFoodSpotting()
	{
		if (m_monsterAI == null || m_character.IsTamed() || !IsCharacterFlying() || m_monsterAI.IsAlerted() || m_monsterAI.GetTargetCreature() != null)
		{
			// Landed, or something to flee from: the game's own AI takes it from here
			m_foodTarget = null;
			return;
		}
		if (m_foodTarget != null)
		{
			m_foodDiveTime += Time.deltaTime;
			if (!IsFood(m_foodTarget) || m_foodDiveTime > FoodDiveTimeout)
			{
				m_foodTarget = null;
				m_foodSpotTimer = FoodSpotInterval;
				return;
			}
			Vector3 position = base.transform.position;
			float ground = (ZoneSystem.instance != null) ? ZoneSystem.instance.GetGroundHeight(position) : m_foodTarget.transform.position.y;
			if (Utils.DistanceXZ(position, m_foodTarget.transform.position) < FoodLandDistance && position.y - Mathf.Max(ground, m_foodTarget.transform.position.y) < FoodLandHeight)
			{
				// Kept on the ground until the food is gone (ManageFlightSuppression lets it fly again after)
				m_monsterAI.m_randomFly = false;
				m_flightSuppressed = true;
				m_character.Land();
				Jotunn.Logger.LogDebug("[FalconFlight] " + base.gameObject.name + ": landed by food (" + m_foodTarget.name + ")");
				m_foodTarget = null;
			}
			return;
		}
		m_foodSpotTimer -= Time.deltaTime;
		if (m_foodSpotTimer > 0f)
		{
			return;
		}
		m_foodSpotTimer = FoodSpotInterval;
		Tameable tameable = GetComponent<Tameable>();
		if (tameable != null && !tameable.IsHungry())
		{
			return;
		}
		m_foodTarget = FindFoodFromAir();
		m_foodDiveTime = 0f;
		if (m_foodTarget != null)
		{
			Jotunn.Logger.LogDebug("[FalconFlight] " + base.gameObject.name + $": spotted {m_foodTarget.name} {Vector3.Distance(base.transform.position, m_foodTarget.transform.position):F1}m away, flying down");
		}
	}

	// The nearest food it eats lying within FoodSpotRange across the ground (at any height below it)
	private ItemDrop FindFoodFromAir()
	{
		Vector3 position = base.transform.position;
		float altitude = (ZoneSystem.instance != null) ? Mathf.Max(0f, position.y - ZoneSystem.instance.GetGroundHeight(position)) : 0f;
		Collider[] colliders = Physics.OverlapSphere(position, Mathf.Sqrt(FoodSpotRange * FoodSpotRange + altitude * altitude) + 1f, LayerMask.GetMask("item"));
		ItemDrop nearest = null;
		float nearestDistance = FoodSpotRange;
		foreach (Collider collider in colliders)
		{
			ItemDrop item = (collider.attachedRigidbody != null) ? collider.attachedRigidbody.GetComponent<ItemDrop>() : null;
			if (item == null || !IsFood(item))
			{
				continue;
			}
			float distance = Utils.DistanceXZ(position, item.transform.position);
			if (distance <= nearestDistance)
			{
				nearest = item;
				nearestDistance = distance;
			}
		}
		return nearest;
	}

	private bool IsFood(ItemDrop item)
	{
		if (item == null || m_monsterAI.m_consumeItems == null)
		{
			return false;
		}
		ZNetView view = item.GetComponent<ZNetView>();
		if (view == null || !view.IsValid())
		{
			return false;
		}
		foreach (ItemDrop food in m_monsterAI.m_consumeItems)
		{
			if (food != null && item.m_itemData.m_shared.m_name == food.m_itemData.m_shared.m_name)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Which way a wild falcon flies while it goes down to food it spotted (false: it isn't).</summary>
	internal bool GetFoodDiveDirection(out Vector3 direction)
	{
		direction = Vector3.zero;
		if (m_foodTarget == null)
		{
			return false;
		}
		Vector3 toFood = m_foodTarget.transform.position + Vector3.up * FoodApproachHeight - base.transform.position;
		if (toFood.sqrMagnitude < 0.01f)
		{
			return false;
		}
		direction = toFood.normalized;
		return true;
	}

	private void ManageTamedFollowFlight()
	{
		if (m_character == null || m_monsterAI == null || !m_character.IsTamed())
		{
			return;
		}
		m_followFlightDiagTimer -= Time.deltaTime;
		if (m_followFlightDiagTimer <= 0f)
		{
			m_followFlightDiagTimer = 5f;
			ShoulderFalcon component = GetComponent<ShoulderFalcon>();
			bool flag = component != null && component.IsOnShoulder;
			Jotunn.Logger.LogDebug($"[FollowFlight] DIAG {base.gameObject.name}: state={m_followState}, " + $"isInFollowFlight={m_isInFollowFlight}, flying={IsCharacterFlying()}, " + "follow=" + ((m_monsterAI.m_follow != null) ? m_monsterAI.m_follow.name : "NULL") + ", " + $"onShoulder={flag}, " + $"monsterAI.enabled={m_monsterAI.enabled}, " + $"Y={base.transform.position.y:F1}");
		}
		if (m_monsterAI.m_follow == null)
		{
			m_summonedLanding = false;
			if (m_followState != FollowFlightState.Grounded)
			{
				TransitionTo(FollowFlightState.Grounded);
				if (IsCharacterFlying())
				{
					m_character.m_flying = false;
				}
			}
			return;
		}
		ShoulderFalcon component2 = GetComponent<ShoulderFalcon>();
		if (component2 != null && component2.IsOnShoulder)
		{
			return;
		}
		if (!m_isInFollowFlight && m_followState != FollowFlightState.Grounded)
		{
			Jotunn.Logger.LogDebug($"[FalconFlight] Ownership recovery: state={m_followState} but not in follow-flight. Resetting to Grounded.");
			m_followState = FollowFlightState.Grounded;
			m_followFlightTimer = 0f;
		}
		if (!m_isInFollowFlight && m_nview != null && m_nview.IsValid() && m_nview.IsOwner())
		{
			int num = m_nview.GetZDO().GetInt(ZDO_FLIGHT_MODE);
			if (num == 1 && IsCharacterFlying())
			{
				Player followPlayer = GetFollowPlayer();
				if (followPlayer != null)
				{
					Jotunn.Logger.LogDebug("[FalconFlight] Ownership recovery: ZDO flightMode=1, re-entering follow-flight orbit.");
					m_followState = FollowFlightState.Grounded;
					m_isInFollowFlight = false;
					TransitionTo(FollowFlightState.Orbiting);
					InitOrbit(followPlayer);
				}
				else
				{
					Jotunn.Logger.LogDebug("[FalconFlight] Ownership recovery: ZDO flightMode=1 but no follow player. Landing.");
					m_nview.GetZDO().Set(ZDO_FLIGHT_MODE, 0);
				}
			}
		}
		Player followPlayer2 = GetFollowPlayer();
		if (followPlayer2 == null)
		{
			return;
		}
		float num2 = Vector3.Distance(base.transform.position, followPlayer2.transform.position);
		float magnitude = followPlayer2.GetVelocity().magnitude;
		if (m_followState != FollowFlightState.Hunting && m_followState != FollowFlightState.Landing)
		{
			TryAutoHunt(followPlayer2);
			if (m_followState == FollowFlightState.Hunting)
			{
				return;
			}
		}
		if (magnitude < 0.3f)
		{
			m_playerStillTimer += Time.deltaTime;
		}
		else
		{
			m_playerStillTimer = 0f;
		}
		switch (m_followState)
		{
		case FollowFlightState.Grounded:
			if (m_followFlightTimer > 0f)
			{
				if (IsCharacterFlying())
				{
					m_character.m_flying = false;
					m_monsterAI.m_randomFly = false;
				}
				m_followFlightTimer -= Time.deltaTime;
				if (!(m_followFlightTimer <= 0f))
				{
					break;
				}
				if (m_playerStillTimer > 2f)
				{
					m_followFlightTimer = 1f;
					break;
				}
				m_monsterAI.m_randomFly = true;
				m_followFlightTimer = UnityEngine.Random.Range(3f, 6f);
				float num3 = ((num2 > 8f) ? 0.7f : 0.5f);
				if (UnityEngine.Random.value < num3)
				{
					TransitionTo(FollowFlightState.Orbiting);
					m_character.m_flying = true;
					InitOrbit(followPlayer2);
				}
				break;
			}
			if (IsCharacterFlying())
			{
				TransitionTo(FollowFlightState.Orbiting);
				InitOrbit(followPlayer2);
				break;
			}
			if (num2 > 12f)
			{
				TransitionTo(FollowFlightState.Approaching);
				m_character.m_flying = true;
				break;
			}
			m_followFlightTimer -= Time.deltaTime;
			if (m_followFlightTimer <= 0f)
			{
				m_followFlightTimer = UnityEngine.Random.Range(3f, 6f);
				float num4 = ((num2 > 8f) ? 0.7f : 0.5f);
				if (UnityEngine.Random.value < num4)
				{
					TransitionTo(FollowFlightState.Orbiting);
					m_character.m_flying = true;
					InitOrbit(followPlayer2);
				}
			}
			break;
		case FollowFlightState.Approaching:
			if (num2 < 15f)
			{
				TransitionTo(FollowFlightState.Orbiting);
				InitOrbit(followPlayer2);
			}
			break;
		case FollowFlightState.Orbiting:
			if (m_playerStillTimer > PlayerStillThreshold)
			{
				TransitionTo(FollowFlightState.Landing);
				m_landingSpiral = 0f;
			}
			else if (num2 > 25f)
			{
				TransitionTo(FollowFlightState.Approaching);
			}
			break;
		case FollowFlightState.Hunting:
			UpdateHunt(followPlayer2);
			break;
		case FollowFlightState.Landing:
			m_landingSpiral += Time.deltaTime / LandingSpiralDuration;
			if (m_landingSpiral >= 1f || !IsCharacterFlying())
			{
				TransitionTo(FollowFlightState.Grounded);
				if (IsCharacterFlying())
				{
					m_character.m_flying = false;
				}
				m_monsterAI.m_randomFly = false;
				m_followFlightTimer = UnityEngine.Random.Range(3f, 6f);
				m_summonedLanding = false;
			}
			else if (magnitude > 1f && !m_summonedLanding)
			{
				TransitionTo(FollowFlightState.Orbiting);
				InitOrbit(followPlayer2);
			}
			break;
		}
	}

	private void TransitionTo(FollowFlightState newState)
	{
		if (m_followState == newState)
		{
			return;
		}
		Jotunn.Logger.LogDebug($"[FalconFlight] Follow state: {m_followState} -> {newState}");
		bool flag = m_followState == FollowFlightState.Grounded;
		bool flag2 = newState == FollowFlightState.Grounded;
		m_followState = newState;
		if (m_nview != null && m_nview.IsValid() && m_nview.IsOwner())
		{
			int value = ((!flag2) ? 1 : 0);
			m_nview.GetZDO().Set(ZDO_FLIGHT_MODE, value);
		}
		if (flag && !flag2 && m_monsterAI != null)
		{
			m_isInFollowFlight = true;
			m_monsterAI.enabled = false;
			if (m_character != null)
			{
				s_followFlightCharacters.Add(m_character);
			}
			if (m_body != null)
			{
				m_body.useGravity = false;
				m_savedInterpolation = m_body.interpolation;
				m_body.interpolation = RigidbodyInterpolation.Interpolate;
			}
			Jotunn.Logger.LogDebug("[FalconFlight] MonsterAI DISABLED for follow-flight, gravity OFF");
		}
		if (!flag2)
		{
			return;
		}
		if (m_character != null)
		{
			m_character.m_flyTurnSpeed = 12f;
			s_followFlightCharacters.Remove(m_character);
		}
		if (m_monsterAI != null && m_isInFollowFlight)
		{
			m_isInFollowFlight = false;
			m_monsterAI.enabled = true;
			if (m_body != null)
			{
				m_body.useGravity = true;
				m_body.interpolation = m_savedInterpolation;
			}
			Jotunn.Logger.LogDebug("[FalconFlight] MonsterAI RE-ENABLED (grounded), gravity ON");
		}
	}

	// Out of follow flight without flying down (perched on the arm, set down, or this switched off): the AI and gravity
	// are back, and other players are told it is no longer flying
	private void LeaveFollowFlight()
	{
		if (m_character != null)
		{
			s_followFlightCharacters.Remove(m_character);
		}
		if (m_isInFollowFlight)
		{
			m_isInFollowFlight = false;
			if (m_monsterAI != null)
			{
				m_monsterAI.enabled = true;
			}
			if (m_body != null)
			{
				m_body.useGravity = true;
				m_body.interpolation = m_savedInterpolation;
			}
		}
		m_followState = FollowFlightState.Grounded;
		m_huntTarget = null;
		// A call to the arm is answered (or dropped) once it is off flying
		m_summonedLanding = false;
		if (m_nview != null && m_nview.IsValid() && m_nview.IsOwner())
		{
			m_nview.GetZDO().Set(ZDO_FLIGHT_MODE, 0);
		}
	}

	private void InitOrbit(Player player)
	{
		m_orbitAngle = Mathf.Atan2(base.transform.position.x - player.transform.position.x, base.transform.position.z - player.transform.position.z);
		m_swoopTimer = 9f + UnityEngine.Random.Range(0f, 9f);
		m_swoopPhase = 0f;
	}

	public void SuppressTakeoff(float duration)
	{
		LeaveFollowFlight();
		m_autoHuntCooldown = Mathf.Max(m_autoHuntCooldown, AutoHuntAfterSetDown);
		m_followFlightTimer = duration;
		if (m_monsterAI != null)
		{
			m_monsterAI.m_randomFly = false;
		}
	}

	public void CommandLandNearby(bool toShoulder)
	{
		if (m_nview != null && m_nview.IsValid() && !m_nview.IsOwner())
		{
			m_nview.InvokeRPC("RPC_CommandLand", toShoulder);
		}
		else
		{
			CommandLandNearbyInternal(toShoulder);
		}
	}

	private void CommandLandNearbyInternal(bool toShoulder)
	{
		m_summonedLanding = true;
		if (m_followState == FollowFlightState.Grounded || m_followState == FollowFlightState.Landing)
		{
			return;
		}
		if (!m_isInFollowFlight)
		{
			if (m_character != null)
			{
				m_character.m_flying = true;
			}
			TransitionTo(FollowFlightState.Orbiting);
			Player followPlayer = GetFollowPlayer();
			if (followPlayer != null)
			{
				InitOrbit(followPlayer);
			}
		}
		TransitionTo(FollowFlightState.Landing);
		m_landingSpiral = 0f;
		Jotunn.Logger.LogDebug($"[FalconFlight] CommandLandNearby(toShoulder={toShoulder}): forcing Landing");
	}

	public void CommandTakeoff()
	{
		if (m_nview != null && m_nview.IsValid() && !m_nview.IsOwner())
		{
			m_nview.InvokeRPC("RPC_CommandTakeoff");
		}
		else
		{
			CommandTakeoffInternal();
		}
	}

	private void CommandTakeoffInternal()
	{
		if (!(m_character == null))
		{
			Player followPlayer = GetFollowPlayer();
			if (!(followPlayer == null))
			{
				m_character.m_flying = true;
				m_followFlightTimer = 0f;
				m_followState = FollowFlightState.Grounded;
				m_isInFollowFlight = false;
				TransitionTo(FollowFlightState.Orbiting);
				InitOrbit(followPlayer);
				Jotunn.Logger.LogDebug("[FalconFlight] CommandTakeoff: forced orbit entry from dismount");
			}
		}
	}

	/// <summary>The player sends it off to hunt (the creatures turned on in the settings) near them; it comes back to their arm after.</summary>
	public void CommandHunt()
	{
		if (m_nview != null && m_nview.IsValid() && !m_nview.IsOwner())
		{
			m_nview.InvokeRPC("RPC_CommandHunt");
		}
		else
		{
			CommandHuntInternal();
		}
	}

	private void CommandHuntInternal()
	{
		StartHunt(commanded: true);
	}

	private void StartHunt(bool commanded)
	{
		if (m_character == null || GetFollowPlayer() == null)
		{
			return;
		}
		m_huntCommanded = commanded;
		m_character.m_flying = true;
		m_followFlightTimer = 0f;
		m_summonedLanding = false;
		if (!m_isInFollowFlight)
		{
			m_followState = FollowFlightState.Grounded;
		}
		m_huntTarget = null;
		m_huntTime = 0f;
		m_huntIdleTime = 0f;
		m_huntSearchTimer = 0f;
		m_huntStruckTarget = false;
		m_huntKills = 0;
		SetHuntPhase(HuntPhase.Searching);
		TransitionTo(FollowFlightState.Hunting);
		Jotunn.Logger.LogDebug("[FalconFlight] Hunt started " + (commanded ? "by the player" : "by itself"));
	}

	private void RPC_CommandHunt(long sender)
	{
		if (!(m_nview == null) && m_nview.IsOwner() && IsAuthorizedCommander(sender))
		{
			CommandHuntInternal();
		}
	}

	private void UpdateHunt(Player player)
	{
		float dt = Time.deltaTime;
		m_huntTime += dt;
		m_huntPhaseTimer += dt;

		// The prey is gone: killed (a dead animal disappears) or out of reach
		if (m_huntTarget == null && m_huntPhase != HuntPhase.Searching)
		{
			if (m_huntStruckTarget && Time.time - m_lastStrikeTime < KillCreditTime)
			{
				OnKill(player);
			}
			else
			{
				SetHuntPhase(HuntPhase.Searching);
			}
		}
		else if (m_huntTarget != null)
		{
			if (m_huntTarget.IsDead())
			{
				if (m_huntStruckTarget)
				{
					OnKill(player);
				}
				else
				{
					m_huntTarget = null;
					SetHuntPhase(HuntPhase.Searching);
				}
			}
			else if (Vector3.Distance(m_huntTarget.transform.position, player.transform.position) > HuntRange() * 1.5f)
			{
				m_huntTarget = null;
				SetHuntPhase(HuntPhase.Searching);
			}
			else if (m_huntTime > HuntTimeout)
			{
				// Can't catch this one: leave it be and look for another
				Jotunn.Logger.LogDebug("[FalconFlight] Hunt: gave up on " + m_huntTarget.name);
				m_huntGaveUpOn = m_huntTarget;
				m_huntGaveUpUntil = Time.time + GaveUpMemory;
				m_huntTarget = null;
				SetHuntPhase(HuntPhase.Searching);
			}
		}

		switch (m_huntPhase)
		{
		case HuntPhase.Searching:
			m_huntIdleTime += dt;
			m_huntSearchTimer -= dt;
			if (m_huntSearchTimer <= 0f)
			{
				m_huntSearchTimer = 0.5f;
				m_huntTarget = FindPrey(player);
				if (m_huntTarget != null)
				{
					m_huntIdleTime = 0f;
					m_huntTime = 0f;
					m_huntStruckTarget = false;
					SetHuntPhase(HuntPhase.Stalking);
					Jotunn.Logger.LogDebug("[FalconFlight] Hunt: target " + m_huntTarget.name);
					break;
				}
			}
			// Nothing left to hunt: back to the player
			if (m_huntIdleTime > HuntGiveUpSearch)
			{
				if (m_huntKills == 0)
				{
					LogNearbyCreatures(player);
				}
				EndHunt(player, m_huntKills > 0 ? null : "$falcon_hunt_none");
			}
			break;
		case HuntPhase.Stalking:
		{
			Vector3 across = m_huntTarget.transform.position - base.transform.position;
			across.y = 0f;
			if (across.magnitude < StoopDistance)
			{
				SetHuntPhase(HuntPhase.Diving);
			}
			break;
		}
		case HuntPhase.Diving:
			if (Vector3.Distance(base.transform.position, m_huntTarget.GetCenterPoint()) < StrikeRange)
			{
				Strike(m_huntTarget);
				SetHuntPhase(HuntPhase.Recovering);
			}
			else if (m_huntPhaseTimer > MaxDiveTime)
			{
				SetHuntPhase(HuntPhase.Recovering);
			}
			break;
		case HuntPhase.Recovering:
			if (m_huntPhaseTimer > RecoverTime)
			{
				SetHuntPhase(HuntPhase.Stalking);
			}
			break;
		}
	}

	// A kill: tell the player, then climb back up and look for the next one
	private void OnKill(Player player)
	{
		m_huntKills++;
		Jotunn.Logger.LogDebug($"[FalconFlight] Hunt: kill {m_huntKills}");
		Tell(player, "$falcon_hunt_kill");
		m_huntTarget = null;
		m_huntStruckTarget = false;
		m_huntIdleTime = 0f;
		m_huntSearchTimer = KillPause;
		SetHuntPhase(HuntPhase.Searching);
	}

	private void SetHuntPhase(HuntPhase phase)
	{
		m_huntPhase = phase;
		m_huntPhaseTimer = 0f;
	}

	private void EndHunt(Player player, string message)
	{
		Jotunn.Logger.LogDebug($"[FalconFlight] Hunt over: {m_huntKills} kill(s) ({message ?? "no message"})");
		m_huntTarget = null;
		m_autoHuntCooldown = AutoHuntCooldown;
		TransitionTo(FollowFlightState.Orbiting);
		InitOrbit(player);
		if (m_huntCommanded)
		{
			Tell(player, message);
			// Back to the arm, as a falconer's bird would
			GetComponent<ShoulderFalcon>()?.ReturnToArm(player);
		}
	}

	private static void Tell(Player player, string message)
	{
		if (message != null && player == Player.m_localPlayer)
		{
			player.Message(MessageHud.MessageType.TopLeft, Localization.instance.Localize(message), 0, null);
		}
	}

	// While it follows the player: off after any prey that comes within hunting range, unless called to the arm
	private void TryAutoHunt(Player player)
	{
		if (!(MainConfig.autoHunt?.Value ?? true) || m_summonedLanding)
		{
			return;
		}
		if (m_autoHuntCooldown > 0f)
		{
			m_autoHuntCooldown -= Time.deltaTime;
			return;
		}
		m_autoHuntCheckTimer -= Time.deltaTime;
		if (m_autoHuntCheckTimer > 0f)
		{
			return;
		}
		m_autoHuntCheckTimer = AutoHuntCheckInterval;
		Character prey = FindPrey(player);
		if (prey != null)
		{
			Jotunn.Logger.LogDebug("[FalconFlight] Spotted " + prey.name + " while following: hunting");
			StartHunt(commanded: false);
		}
	}

	// The nearest wild creature it hunts within hunting range of the player (not one it couldn't catch)
	private Character FindPrey(Player player)
	{
		float range = HuntRange();
		Character best = null;
		float bestDistance = float.MaxValue;
		foreach (Character c in Character.GetAllCharacters())
		{
			if (c == null || (c == m_huntGaveUpOn && Time.time < m_huntGaveUpUntil) || c.IsDead() || c.IsTamed() || !MainConfig.IsPrey(Utils.GetPrefabName(c.gameObject)))
			{
				continue;
			}
			if (Vector3.Distance(c.transform.position, player.transform.position) > range)
			{
				continue;
			}
			float d = Vector3.Distance(c.transform.position, base.transform.position);
			if (d < bestDistance)
			{
				bestDistance = d;
				best = c;
			}
		}
		return best;
	}

	// When it finds nothing: the creatures near the player, and why each isn't prey
	private void LogNearbyCreatures(Player player)
	{
		float range = HuntRange();
		var seen = new List<string>();
		foreach (Character c in Character.GetAllCharacters())
		{
			if (c == null || c.IsPlayer() || c == m_character)
			{
				continue;
			}
			float distance = Vector3.Distance(c.transform.position, player.transform.position);
			if (distance > range * 2f)
			{
				continue;
			}
			string prefab = Utils.GetPrefabName(c.gameObject);
			string why = !MainConfig.IsPrey(prefab) ? "not hunted" : distance > range ? "out of range" : c.IsDead() ? "dead" : c.IsTamed() ? "tamed" : (c == m_huntGaveUpOn && Time.time < m_huntGaveUpUntil) ? "gave up on it" : "prey";
			seen.Add($"{prefab} {distance:F0}m ({why})");
		}
		Jotunn.Logger.LogDebug($"[FalconFlight] Hunt: no prey within {range:F0}m. Creatures within {range * 2f:F0}m: " + (seen.Count > 0 ? string.Join(", ", seen) : "none"));
	}

	private void Strike(Character prey)
	{
		float damage = (MainConfig.huntDamage?.Value ?? 10f) * (1f + 0.5f * (m_character.GetLevel() - 1));
		HitData hit = new HitData();
		hit.m_damage.m_slash = damage;
		hit.m_point = prey.GetCenterPoint();
		hit.m_dir = (prey.GetCenterPoint() - base.transform.position).normalized;
		hit.m_pushForce = 2f;
		hit.m_hitType = HitData.HitType.EnemyHit;
		hit.SetAttacker(m_character);
		prey.Damage(hit);
		m_lastStrikeTime = Time.time;
		m_huntStruckTarget = true;
		Jotunn.Logger.LogDebug($"[FalconFlight] Hunt: struck {prey.name} for {damage:F0}");
	}

	private static float HuntRange() => MainConfig.huntRange?.Value ?? 40f;

	private Vector3 ComputeHuntVelocity(Vector3 playerPosition, float flySlowSpeed, float flyFastSpeed)
	{
		Vector3 target;
		float speed;
		Character prey = m_huntTarget;
		if (prey == null || m_huntPhase == HuntPhase.Searching)
		{
			// Wide, high circles over the player
			target = playerPosition + new Vector3(Mathf.Sin(m_orbitAngle) * HuntSearchRadius, HuntSearchAltitude, Mathf.Cos(m_orbitAngle) * HuntSearchRadius);
			speed = flySlowSpeed;
		}
		else if (m_huntPhase == HuntPhase.Diving)
		{
			// Straight at it, as fast as it goes
			Vector3 dive = prey.GetCenterPoint() - base.transform.position;
			return dive.normalized * flyFastSpeed;
		}
		else if (m_huntPhase == HuntPhase.Recovering)
		{
			Vector3 away = base.transform.position - prey.transform.position;
			away.y = 0f;
			away = away.sqrMagnitude > 0.01f ? away.normalized : base.transform.forward;
			return (away + Vector3.up * 1.2f).normalized * flySlowSpeed;
		}
		else
		{
			target = prey.transform.position + Vector3.up * StalkAltitude;
			speed = flyFastSpeed;
		}
		float ground = (ZoneSystem.instance != null) ? ZoneSystem.instance.GetGroundHeight(target) : target.y;
		target.y = Mathf.Max(target.y, ground + 3f);
		Vector3 to = target - base.transform.position;
		float distance = to.magnitude;
		speed = Mathf.Lerp(flySlowSpeed * 0.5f, speed, Mathf.Clamp01(distance / 10f));
		return distance > 0.3f ? to.normalized * speed : Vector3.zero;
	}


	private void OrientTowardOwner()
	{
		if (m_character == null || m_monsterAI == null || !m_character.IsTamed() || IsCharacterFlying() || m_monsterAI.m_follow == null)
		{
			return;
		}
		ShoulderFalcon component = GetComponent<ShoulderFalcon>();
		if (component != null && component.IsOnShoulder)
		{
			return;
		}
		Player followPlayer = GetFollowPlayer();
		if (followPlayer == null)
		{
			return;
		}
		float num = Vector3.Distance(base.transform.position, followPlayer.transform.position);
		if (num > 5f || num < 0.5f)
		{
			return;
		}
		Vector3 vector = followPlayer.transform.position - base.transform.position;
		vector.y = 0f;
		if (!(vector.sqrMagnitude < 0.01f))
		{
			float num2 = ((m_body != null) ? new Vector2(m_body.linearVelocity.x, m_body.linearVelocity.z).magnitude : 0f);
			if (!(num2 > 1f))
			{
				m_character.m_moveDir = vector.normalized * 0.01f;
				m_character.m_lookDir = vector.normalized;
			}
		}
	}

	// Run by this game now, after it watched another game fly it: its AI and gravity back, unless it was sent off
	// flying from here already (follow flight keeps them off)
	private void RestoreAfterNonOwnerFlight()
	{
		if (!m_nonOwnerFollowFlight)
		{
			return;
		}
		m_nonOwnerFollowFlight = false;
		if (m_isInFollowFlight)
		{
			return;
		}
		if (m_monsterAI != null)
		{
			m_monsterAI.enabled = true;
		}
		if (m_body != null)
		{
			m_body.useGravity = true;
		}
		Jotunn.Logger.LogDebug("[FalconFlight] Now run by this game: AI restored");
	}

	private void SyncNonOwnerFlightMode()
	{
		if (m_nview == null || !m_nview.IsValid())
		{
			return;
		}
		int num = m_nview.GetZDO().GetInt(ZDO_FLIGHT_MODE);
		bool flag = num == 1;
		if (flag && !m_nonOwnerFollowFlight)
		{
			m_nonOwnerFollowFlight = true;
			if (m_monsterAI != null)
			{
				m_monsterAI.enabled = false;
			}
			if (m_body != null)
			{
				m_body.useGravity = false;
			}
			Jotunn.Logger.LogDebug("[FalconFlight] Non-owner: follow-flight mode ON (AI disabled)");
		}
		else if (!flag && m_nonOwnerFollowFlight)
		{
			m_nonOwnerFollowFlight = false;
			if (m_monsterAI != null)
			{
				m_monsterAI.enabled = true;
			}
			if (m_body != null)
			{
				m_body.useGravity = true;
			}
			Jotunn.Logger.LogDebug("[FalconFlight] Non-owner: follow-flight mode OFF (AI restored)");
		}
	}

	private void RPC_CommandLand(long sender, bool toShoulder)
	{
		if (!(m_nview == null) && m_nview.IsOwner() && IsAuthorizedCommander(sender))
		{
			CommandLandNearbyInternal(toShoulder);
		}
	}

	private void RPC_CommandTakeoff(long sender)
	{
		if (!(m_nview == null) && m_nview.IsOwner() && IsAuthorizedCommander(sender))
		{
			CommandTakeoffInternal();
		}
	}

	private bool IsAuthorizedCommander(long senderSessionId)
	{
		Player followPlayer = GetFollowPlayer();
		if (followPlayer == null)
		{
			return true;
		}
		ZNetView component = followPlayer.GetComponent<ZNetView>();
		if (component == null || !component.IsValid())
		{
			return true;
		}
		return component.GetZDO().GetOwner() == senderSessionId;
	}

	// For other players: 1 the whistle and the falcon's chirp (called), 2 the chirp alone (sent hunting)
	private void RPC_PlayWhistleSFX(long sender, int sfxType)
	{
		if (sender == ZDOMan.GetSessionID())
		{
			return;
		}
		ZNetScene instance = ZNetScene.instance;
		if (instance == null)
		{
			return;
		}
		GameObject prefab = instance.GetPrefab("FH_SFX_Whistle");
		if (sfxType == 1 && prefab != null)
		{
			// From the player who whistled (each player's object is owned by their own game), else from the falcon
			Player caller = Player.GetAllPlayers().Find(p => p != null && p.GetOwner() == sender);
			UnityEngine.Object.Instantiate(prefab, caller != null ? caller.transform.position : base.transform.position, Quaternion.identity);
		}
		if (sfxType == 1 || sfxType == 2)
		{
			GameObject prefab2 = instance.GetPrefab("FH_SFX_Chirp");
			if (prefab2 != null)
			{
				StartCoroutine(DelayedRemoteSFX(prefab2, base.transform.position, 0.4f));
			}
		}
	}

	private static IEnumerator DelayedRemoteSFX(GameObject prefab, Vector3 position, float delay)
	{
		yield return new WaitForSeconds(delay);
		UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
	}

	private bool IsCharacterFlying()
	{
		return m_character != null && m_character.m_flying;
	}

	private Player GetFollowPlayer()
	{
		if (m_monsterAI == null || m_monsterAI.m_follow == null)
		{
			return null;
		}
		return m_monsterAI.m_follow.GetComponent<Player>();
	}
}
