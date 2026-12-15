using UnityEngine;

internal sealed class EnterAreaMission : AreaMission
{
	private BoxCollider hull;

	internal override void OnEnter()
	{
		base.OnEnter();
		PlayerTank.TryGetComponent(out hull);
	}

	protected override bool Crossed(Vector3 start, Vector3 end, Vector3 size)
	{
		var bounds = new Bounds(Vector3.zero, size);
		if (bounds.Contains(end) || TouchesHull()) return true;
		if (bounds.Contains(start)) return false;

		// A single tick can carry the tank through the entire zone.
		Vector3 travel = end - start;
		float length = travel.magnitude;
		return length > 0f && bounds.IntersectRay(new Ray(start, travel / length), out float distance)
			&& distance <= length;
	}

	private bool TouchesHull()
	{
		if (hull == null || !hull.enabled) return false;

		Target.transform.GetPositionAndRotation(out Vector3 pos, out Quaternion rot);
		return Physics.ComputePenetration(hull, PlayerTank.position, PlayerTank.rotation,
			Target, pos, rot, out _, out _);
	}
}
