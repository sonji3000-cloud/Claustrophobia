using Fusion;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody), typeof(NetworkObject), typeof(NetworkTransform))]
public sealed class StreetProp : NetworkBehaviour
{
	private enum Response { Splinter, Dent, Topple, Collapse }

	[SerializeField] private Response response;
	[SerializeField, Min(0.1f)] private float impactSpeed = 3f;
	[SerializeField, Min(0f)] private float pushTime = 0.3f;
	[SerializeField] private MeshFilter mesh;
	[SerializeField] private MeshRenderer visual;
	[SerializeField] private Mesh damagedMesh;
	[SerializeField] private Collider[] solidColliders;
	[SerializeField] private Collider releasedCollider;
	[SerializeField] private Rigidbody[] fragments;

	[Networked, OnChangedRender(nameof(OnLaunchChanged))]
	private Vector2 Launch { get; set; }

	private Rigidbody body;
	private StreetPropLifetime lifetime;
	private Vector2 pendingLaunch;
	private bool isHost;
	private Rigidbody pushingTank;
	private double lastPush = double.NegativeInfinity;
	private float pushedFor;
	private bool changed;

	private void Awake()
	{
		body = GetComponent<Rigidbody>();
		TryGetComponent(out lifetime);
	}

	public override void Spawned()
	{
		isHost = HasStateAuthority && Runner.IsServer;
		if (isHost) return;

		body.collisionDetectionMode = CollisionDetectionMode.Discrete;
		body.interpolation = RigidbodyInterpolation.None;
		body.isKinematic = true;
		ShowImpact(false);
	}

	public override void Despawned(NetworkRunner runner, bool hasState)
	{
		isHost = false;
	}

	public override void FixedUpdateNetwork()
	{
		if (!isHost || !Runner.IsForward) return;

		// Physics contacts may occur between two Fusion ticks.
		if (pendingLaunch != Vector2.zero)
		{
			Launch = pendingLaunch;
			pendingLaunch = Vector2.zero;
		}

		if (lifetime != null && lifetime.ShouldRemove(Runner))
			Runner.Despawn(Object);
	}

	private void OnLaunchChanged()
	{
		if (!isHost) ShowImpact(true);
	}

	private void ShowImpact(bool scatter)
	{
		if (changed || Launch == Vector2.zero) return;

		Vector3 velocity = new Vector3(Launch.x, 0f, Launch.y);
		ApplyImpact(velocity.normalized, velocity.magnitude, scatter);
	}

	private void OnCollisionEnter(Collision collision)
	{
		if (!isHost) return;

		if (lifetime != null) lifetime.StartTimer(collision.rigidbody, Runner);
		CheckImpact(collision);
	}

	private void OnCollisionStay(Collision collision) => CheckImpact(collision);

	private void CheckImpact(Collision collision)
	{
		if (!isHost || changed || collision.contactCount == 0) return;

		Rigidbody tank = collision.rigidbody;
		if (tank == null || tank.isKinematic || !tank.TryGetComponent(out TankMotor motor)) return;

		ContactPoint contact = collision.GetContact(0);
		Vector3 toward = Vector3.ProjectOnPlane(contact.point - tank.worldCenterOfMass, Vector3.up);
		Vector3 dir = Vector3.ProjectOnPlane(contact.normal, Vector3.up).normalized;
		if (dir.sqrMagnitude < 0.01f || toward.sqrMagnitude < 0.01f) return;
		if (Vector3.Dot(dir, toward) < 0f) dir = -dir;

		float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, dir));
		if (speed < impactSpeed && (!body.isKinematic || !IsPushed(tank, motor, dir))) return;

		float launchSpeed = Mathf.Clamp(speed, 1.15f, 3f);
		pendingLaunch = new Vector2(dir.x, dir.z) * launchSpeed;
		ApplyImpact(dir, launchSpeed, true);
	}

	private void ApplyImpact(Vector3 dir, float speed, bool scatter)
	{
		changed = true;
		switch (response)
		{
			case Response.Splinter:
				Splinter(dir, scatter);
				break;
			case Response.Dent:
				mesh.sharedMesh = damagedMesh;
				SwapCollider();
				break;
			case Response.Topple:
			case Response.Collapse:
				if (damagedMesh != null) mesh.sharedMesh = damagedMesh;
				SwapCollider();
				if (!isHost) break;

				body.isKinematic = false;
				body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
				body.linearVelocity = dir * speed;
				body.angularVelocity = Vector3.Cross(Vector3.up, dir) * 1.7f;
				break;
		}
		if (lifetime != null) lifetime.RefreshTankContacts();
	}

	private bool IsPushed(Rigidbody tank, TankMotor motor, Vector3 dir)
	{
		double now = Time.fixedTimeAsDouble;
		Vector3 drive = tank.rotation * Vector3.forward * motor.ForwardCommand;
		if (Vector3.Dot(drive, dir) <= 0.08f)
		{
			if (tank == pushingTank) pushedFor = 0f;
			return false;
		}
		if (tank == pushingTank && now == lastPush) return false;
		if (tank != pushingTank || now - lastPush > Time.fixedDeltaTime * 1.5)
			pushedFor = 0f;

		pushingTank = tank;
		lastPush = now;
		pushedFor += Time.fixedDeltaTime;
		return pushedFor >= pushTime;
	}

	private void SwapCollider()
	{
		foreach (var collider in solidColliders) collider.enabled = false;
		if (releasedCollider != null) releasedCollider.enabled = true;
	}

	private void Splinter(Vector3 dir, bool showPieces)
	{
		Vector3 velocity = body.linearVelocity;
		Vector3 center = body.worldCenterOfMass;
		visual.enabled = false;
		SwapCollider();
		body.detectCollisions = false;
		body.isKinematic = true;
		if (!showPieces) return;

		Transform parent = transform.parent;
		foreach (Rigidbody fragment in fragments)
		{
			Transform piece = fragment.transform;
			Vector3 scatter = (piece.position - center).normalized;
			piece.SetParent(parent, true);
			fragment.gameObject.SetActive(true);
			fragment.linearVelocity = velocity + 1.4f * dir + 0.7f * scatter + Vector3.up * 0.5f;
			fragment.angularVelocity = Vector3.Cross(scatter, Vector3.up) * 3f;
		}
	}
}
