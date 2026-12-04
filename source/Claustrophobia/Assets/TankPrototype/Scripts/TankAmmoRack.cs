using UnityEngine;

/// <summary>Issues reserve ammunition or represents one refillable ready-rack slot.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CrewDevice))]
public sealed class TankAmmoRack : MonoBehaviour
{
	[SerializeField] private CrewDevice device;
	[SerializeField] private TankRound roundPrefab;
	[SerializeField] private MeshRenderer storedRound;
	[SerializeField] private Collider roundCollider;
	[SerializeField, Range(0, 31)] private int slotIndex;

	internal TankRound RoundPrefab => roundPrefab;
	internal bool HasSlot => storedRound != null;
	internal uint SlotBit => HasSlot ? 1u << slotIndex : 0;
	internal bool IsFull { get; private set; } = true;

	internal void ApplyStock(bool full)
	{
		if (!HasSlot || IsFull == full) return;

		IsFull = full;
		storedRound.enabled = full;
		if (roundCollider != null) roundCollider.enabled = full;
	}

	internal bool TryUse(CrewInteract user)
	{
		CrewCarry carry = user != null ? user.Carry : null;
		if (!isActiveAndEnabled || device == null || roundPrefab == null || carry == null) return false;

		if (carry.Held != null)
		{
			if (!HasSlot || IsFull || !carry.TryStore(device)) return false;
			if (!carry.UsesNetwork) ApplyStock(true);
			return true;
		}

		if (!IsFull || !carry.CanTake(device)) return false;
		if (carry.UsesNetwork) return carry.RequestTake(device);

		TankRound round = Instantiate(roundPrefab, transform.root);
		round.MarkIssued();
		if (carry.TryTake(round, device))
		{
			ApplyStock(false);
			return true;
		}

		round.Consume();
		return false;
	}
}
