using UnityEngine;

/// <summary>One contact point on a shared crew device.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public sealed class CrewGrip : MonoBehaviour
{
	[SerializeField] private CrewDevice device;

	private BoxCollider zone;

	public CrewDevice Device => device;
	public CrewHand Holder { get; private set; }
	public bool IsHeld => Holder != null;

	private void Awake() => zone = GetComponent<BoxCollider>();

	// The hand may have moved since the last physics step.
	internal bool CanGrip(Collider sensor)
	{
		return isActiveAndEnabled && !IsHeld && zone.enabled
			&& Physics.ComputePenetration(zone, transform.position, transform.rotation,
				sensor, sensor.transform.position, sensor.transform.rotation, out _, out _);
	}

	internal bool TryGrip(CrewHand hand)
	{
		if (!isActiveAndEnabled || IsHeld || hand == null || !hand.isActiveAndEnabled) return false;
		if (!hand.Interaction.TryGrip(this, hand.Side)) return false;

		Holder = hand;
		return true;
	}

	internal void ClearHolder() => Holder = null;

	private void OnDisable()
	{
		if (Holder != null) Holder.Release();
	}
}
