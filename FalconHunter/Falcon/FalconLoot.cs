using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace FalconHunter;

/// <summary>
/// The loot a falcon carries back from its kills (the Bring Back Loot setting). The items stay in the world the whole
/// time: the game running the falcon takes them over (as a player picking them up does), holds them still under the
/// falcon's feet, with their colliders off (so neither the falcon nor a player's auto pickup bumps into them), and moves
/// them with it; every other game sees them move with the falcon. Delivered, they go into the player's inventory (when
/// the player is this game's and there is room) or drop at the player's feet. Anything that stops the carrying (the
/// falcon dies, is unloaded, or is run by another game now) lets the items fall where they are, so nothing is ever lost.
/// <see cref="FalconFlightBehavior"/> decides what to pick up and when to deliver.
/// </summary>
public class FalconLoot : MonoBehaviour
{
	private sealed class Carried
	{
		public ItemDrop Item;
		public ZNetView View;
		public Rigidbody Body;
		// Waiting to be handed over by the game that ran the item (it isn't held until then)
		public bool Held;
		public float GrabbedAt;
		public Collider[] Colliders;
		public bool[] CollidersEnabled;
		public Floating Floating;
		public bool FloatingEnabled;
	}

	// Seconds it waits for an item to be handed over before leaving it
	private const float HandOverTimeout = 4f;

	// Where the items hang: this far under the falcon's feet, each next one a little lower
	private const float CarryDrop = 0.12f;
	private const float CarrySpacing = 0.1f;

	// How quickly a picked up item is drawn up to the falcon's feet
	private const float CarryFollow = 20f;

	// Delivered: this far in front of the player, this high
	private const float DeliverAhead = 0.8f;
	private const float DeliverHeight = 1f;

	// Every falcon's loot, so two falcons never go for the same item
	private static readonly List<FalconLoot> s_all = new List<FalconLoot>();

	private readonly List<Carried> m_items = new List<Carried>();

	private ZNetView m_nview;

	/// <summary>Holding at least one item.</summary>
	internal bool IsCarrying
	{
		get
		{
			foreach (Carried carried in m_items)
			{
				if (carried.Held && carried.Item != null)
				{
					return true;
				}
			}
			return false;
		}
	}

	/// <summary>Waiting for an item to be handed over.</summary>
	internal bool HasPending
	{
		get
		{
			foreach (Carried carried in m_items)
			{
				if (!carried.Held && carried.Item != null)
				{
					return true;
				}
			}
			return false;
		}
	}

	private void Awake()
	{
		m_nview = GetComponent<ZNetView>();
	}

	/// <summary>Held by any falcon (in this game), or waited for by one.</summary>
	internal static bool IsClaimed(ItemDrop item)
	{
		foreach (FalconLoot loot in s_all)
		{
			if (loot != null && loot.Has(item))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Already holding this item, or waiting for it.</summary>
	internal bool Has(ItemDrop item)
	{
		foreach (Carried carried in m_items)
		{
			if (carried.Item == item)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Picks up the item: held at once if this game runs it, otherwise once the game running it hands it over.</summary>
	internal void Grab(ItemDrop item)
	{
		if (item == null || IsClaimed(item))
		{
			return;
		}
		ZNetView view = item.GetComponent<ZNetView>();
		if (view == null || !view.IsValid())
		{
			return;
		}
		Carried carried = new Carried { Item = item, View = view, Body = item.GetComponent<Rigidbody>(), GrabbedAt = Time.time };
		m_items.Add(carried);
		if (view.IsOwner())
		{
			Hold(carried);
		}
		else
		{
			item.RequestOwn();
		}
	}

	private void LateUpdate()
	{
		if (m_items.Count == 0)
		{
			return;
		}
		// Run by another game now (it knows nothing of the items): they fall
		if (m_nview == null || !m_nview.IsValid() || !m_nview.IsOwner())
		{
			ReleaseAll();
			return;
		}
		int index = 0;
		for (int i = m_items.Count - 1; i >= 0; i--)
		{
			Carried carried = m_items[i];
			if (carried.Item == null || carried.View == null || !carried.View.IsValid())
			{
				// Picked up meanwhile (by a player), or gone
				m_items.RemoveAt(i);
				continue;
			}
			if (!carried.Held)
			{
				if (carried.View.IsOwner())
				{
					Hold(carried);
				}
				else if (Time.time - carried.GrabbedAt > HandOverTimeout)
				{
					m_items.RemoveAt(i);
					Jotunn.Logger.LogDebug("[FalconLoot] " + carried.Item.name + " wasn't handed over: left");
				}
				else
				{
					// (Asks again only after a wait that grows each time)
					carried.Item.RequestOwn();
				}
				continue;
			}
			if (!carried.View.IsOwner())
			{
				// Taken over by another game (a player there picking it up): theirs now
				Unfreeze(carried);
				m_items.RemoveAt(i);
				continue;
			}
		}
		// The held items, under the falcon's feet, the first one highest
		foreach (Carried carried in m_items)
		{
			if (!carried.Held)
			{
				continue;
			}
			Vector3 target = transform.position + Vector3.down * (CarryDrop + CarrySpacing * index++);
			Vector3 position = Vector3.Lerp(carried.Item.transform.position, target, 1f - Mathf.Exp(-CarryFollow * Time.deltaTime));
			carried.Item.transform.position = position;
			if (carried.Body != null)
			{
				carried.Body.position = position;
			}
		}
	}

	// Held still: no physics, no collisions, no floating
	private static void Hold(Carried carried)
	{
		carried.Held = true;
		if (carried.Body != null)
		{
			if (!carried.Body.isKinematic)
			{
				carried.Body.linearVelocity = Vector3.zero;
				carried.Body.angularVelocity = Vector3.zero;
			}
			carried.Body.isKinematic = true;
		}
		carried.Colliders = carried.Item.GetComponentsInChildren<Collider>();
		carried.CollidersEnabled = new bool[carried.Colliders.Length];
		for (int i = 0; i < carried.Colliders.Length; i++)
		{
			carried.CollidersEnabled[i] = carried.Colliders[i].enabled;
			carried.Colliders[i].enabled = false;
		}
		carried.Floating = carried.Item.GetComponent<Floating>();
		if (carried.Floating != null)
		{
			carried.FloatingEnabled = carried.Floating.enabled;
			carried.Floating.enabled = false;
		}
		Jotunn.Logger.LogDebug("[FalconLoot] picked up " + carried.Item.name);
	}

	// Free again: physics, collisions and floating as they were
	private static void Unfreeze(Carried carried)
	{
		if (!carried.Held || carried.Item == null)
		{
			return;
		}
		carried.Held = false;
		if (carried.Colliders != null)
		{
			for (int i = 0; i < carried.Colliders.Length; i++)
			{
				if (carried.Colliders[i] != null)
				{
					carried.Colliders[i].enabled = carried.CollidersEnabled[i];
				}
			}
		}
		if (carried.Floating != null)
		{
			carried.Floating.enabled = carried.FloatingEnabled;
		}
		if (carried.Body != null)
		{
			carried.Body.isKinematic = false;
			carried.Body.linearVelocity = Vector3.zero;
			carried.Body.angularVelocity = Vector3.zero;
		}
	}

	/// <summary>Lets go of everything: the items fall where they are.</summary>
	internal void ReleaseAll()
	{
		foreach (Carried carried in m_items)
		{
			Unfreeze(carried);
		}
		m_items.Clear();
	}

	/// <summary>
	/// Gives the player what it holds: into their inventory if they are this game's player and there is room (the game's
	/// own pick up, with its message), otherwise dropped in front of them. Returns what it brought ("Deer meat x2, Deer
	/// hide"), or null if it held nothing.
	/// </summary>
	internal string DeliverTo(Player player)
	{
		if (player == null)
		{
			ReleaseAll();
			return null;
		}
		Dictionary<string, int> amounts = new Dictionary<string, int>();
		List<string> order = new List<string>();
		Vector3 spot = player.transform.position + player.transform.forward * DeliverAhead + Vector3.up * DeliverHeight;
		foreach (Carried carried in m_items)
		{
			if (!carried.Held || carried.Item == null || carried.View == null || !carried.View.IsValid())
			{
				continue;
			}
			// (Its saved stack, should the game that dropped it have changed it)
			carried.Item.Load();
			ItemDrop.ItemData data = carried.Item.m_itemData;
			string name = data.m_shared.m_name;
			int stack = data.m_stack;
			Unfreeze(carried);
			carried.Item.transform.position = spot;
			if (carried.Body != null)
			{
				carried.Body.position = spot;
			}
			if (player == Player.m_localPlayer && carried.View.IsOwner())
			{
				// Fails (and leaves it lying there) when the inventory has no room
				player.Pickup(carried.Item.gameObject, autoequip: false, autoPickupDelay: false);
			}
			if (!amounts.ContainsKey(name))
			{
				amounts[name] = 0;
				order.Add(name);
			}
			amounts[name] += stack;
		}
		m_items.Clear();
		if (order.Count == 0)
		{
			return null;
		}
		StringBuilder text = new StringBuilder();
		foreach (string name in order)
		{
			if (text.Length > 0)
			{
				text.Append(", ");
			}
			text.Append(Localization.instance.Localize(name));
			if (amounts[name] > 1)
			{
				text.Append(" x").Append(amounts[name]);
			}
		}
		return text.ToString();
	}

	private void OnEnable()
	{
		s_all.Add(this);
	}

	private void OnDisable()
	{
		s_all.Remove(this);
		ReleaseAll();
	}
}
