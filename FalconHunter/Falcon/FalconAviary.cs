using System;
using System.Collections.Generic;
using UnityEngine;

namespace FalconHunter;

/// <summary>A piece with perches a falcon sits on (held there by <see cref="FalconNestPerch"/>): a nesting box or an aviary.</summary>
internal interface IFalconPerchHolder
{
	Transform transform { get; }

	/// <summary>Its perch by number (null: no such perch).</summary>
	Transform GetPerch(int index);

	/// <summary>Which way a falcon sitting on this perch faces.</summary>
	Quaternion PerchFacing(Transform perch);

	/// <summary>Where a falcon sitting on this perch stands (its feet).</summary>
	Vector3 PerchPosition(Transform perch);
}

/// <summary>
/// The falcon aviary: a perch bar with its perches (the "perch_point_" points in the model, in the order of their
/// numbers). A falcon set down off the arm goes onto the nearest aviary's free perch (<see cref="FindFreePerch"/>), where
/// it waits, as on a nesting box's perch, until a player calls it.
/// </summary>
public class FalconAviary : MonoBehaviour, IFalconPerchHolder
{
	private const string PerchPrefix = "perch_point_";

	// How far above its perch point, and in front of it (the way it faces), a falcon stands on the bar (metres)
	private const float PerchRaise = 0.02f;
	private const float PerchForward = 0.05f;

	// The aviaries loaded in this game
	private static readonly List<FalconAviary> s_instances = new List<FalconAviary>();

	private ZNetView m_nview;
	private Transform[] m_perches = Array.Empty<Transform>();

	private void Awake()
	{
		m_nview = GetComponent<ZNetView>();
		// The building ghost has no save data: it only shows the aviary
		if (m_nview == null || !m_nview.IsValid())
		{
			return;
		}
		List<Transform> perches = new List<Transform>();
		foreach (Transform child in GetComponentsInChildren<Transform>(true))
		{
			if (child.name.StartsWith(PerchPrefix, StringComparison.Ordinal))
			{
				perches.Add(child);
			}
		}
		perches.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
		m_perches = perches.ToArray();
		if (m_perches.Length == 0)
		{
			Jotunn.Logger.LogWarning("[Aviary] No " + PerchPrefix + " points found in " + name);
		}
		s_instances.Add(this);
	}

	private void OnDestroy()
	{
		s_instances.Remove(this);
	}

	public Transform GetPerch(int index)
	{
		return index >= 0 && index < m_perches.Length ? m_perches[index] : null;
	}

	/// <summary>A falcon on the perch faces the way the perch point does (in the model: the aviary's front).</summary>
	public Quaternion PerchFacing(Transform perch)
	{
		Vector3 forward = perch.forward;
		forward.y = 0f;
		return forward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward.normalized, Vector3.up) : transform.rotation;
	}

	/// <summary>
	/// On the bar, not in it: the perch point lifted <see cref="PerchRaise"/> and moved <see cref="PerchForward"/> the way
	/// the falcon faces (at the points themselves its feet sank into the bar, and it sat behind it).
	/// </summary>
	public Vector3 PerchPosition(Transform perch)
	{
		return perch.position + Vector3.up * PerchRaise + PerchFacing(perch) * Vector3.forward * PerchForward;
	}

	// Its first perch (in number order) no falcon is on (none: -1)
	private int FreePerch()
	{
		for (int i = 0; i < m_perches.Length; i++)
		{
			if (m_perches[i] != null && !FalconNestBox.IsTaken(PerchPosition(m_perches[i])))
			{
				return i;
			}
		}
		return -1;
	}

	/// <summary>
	/// A falcon just tamed (in the game running it) is put on the nearest aviary's free perch, following nobody, and the
	/// player who tamed it (the nearest) is told. False: no aviary has a perch free (nothing is done).
	/// </summary>
	internal static bool SendToFreePerch(Character falcon)
	{
		ZNetView view = falcon != null ? falcon.GetComponent<ZNetView>() : null;
		FalconNestPerch perched = falcon != null ? falcon.GetComponent<FalconNestPerch>() : null;
		if (view == null || !view.IsValid() || !view.IsOwner() || perched == null || perched.IsPerched())
		{
			return false;
		}
		FalconAviary aviary = FindFreePerch(falcon.transform.position, out int perch);
		if (aviary == null)
		{
			Jotunn.Logger.LogDebug("[Aviary] " + falcon.name + " tamed, but no aviary perch is free");
			return false;
		}
		Player tamer = Player.GetClosestPlayer(falcon.transform.position, 60f);
		MonsterAI ai = falcon.GetComponent<MonsterAI>();
		ai?.SetFollowTarget(null);
		view.GetZDO().Set(ZDOVars.s_follow, "");
		perched.PerchOn(aviary, perch);
		// (Its home spot is the aviary, should it be let go there: the aviary taken down)
		ai?.SetPatrolPoint();
		Jotunn.Logger.LogDebug($"[Aviary] {falcon.name} tamed: to {aviary.name}'s perch {perch}");
		FalconNames.Tell(tamer, falcon, "aviary_go");
		return true;
	}

	/// <summary>
	/// The aviary loaded in this game nearest to <paramref name="from"/> that has a perch free, and that perch
	/// (null and -1: none has).
	/// </summary>
	internal static FalconAviary FindFreePerch(Vector3 from, out int perch)
	{
		FalconAviary nearest = null;
		perch = -1;
		float nearestDistance = float.MaxValue;
		foreach (FalconAviary aviary in s_instances)
		{
			if (aviary == null || aviary.m_nview == null || !aviary.m_nview.IsValid())
			{
				continue;
			}
			float distance = Vector3.Distance(from, aviary.transform.position);
			if (distance >= nearestDistance)
			{
				continue;
			}
			int free = aviary.FreePerch();
			if (free >= 0)
			{
				nearest = aviary;
				perch = free;
				nearestDistance = distance;
			}
		}
		return nearest;
	}
}
