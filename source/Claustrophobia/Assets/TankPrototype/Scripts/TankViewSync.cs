using Fusion;
using UnityEngine;

// After the remote hull correction (0), before the marker (20) and MonitorPing (30).
[DefaultExecutionOrder(10)]
[DisallowMultipleComponent]
public sealed class TankViewSync : NetworkBehaviour, IAfterTick
{
	[SerializeField] private TankAim aim;
	[SerializeField] private Camera feed;
	[SerializeField] private Transform turretModel;
	[SerializeField] private Transform mantletModel;
	[SerializeField] private Transform barrelModel;

	private struct Hull
	{
		public double Time;
		public Vector3 Position;
		public Quaternion Rotation;
	}

	private struct View : INetworkStruct
	{
		// World pose of the turret, with pitch relative to its hinge.
		public Vector3 Position;
		public Quaternion Rotation;
		public float Pitch;
	}

	[Networked] private View Snapshot { get; set; }

	// Power of two. Covers a maximum-length frame at the project rates.
	private const int Capacity = 32;
	private readonly Hull[] hulls = new Hull[Capacity];
	private readonly Vector2[] angles = new Vector2[Capacity];
	private int head, count, ticks;
	private int anchorTick;
	private double anchorTime;
	private bool anchored;

	private Rigidbody body;
	private Transform view, yawPivot;
	private Pose mount, hinge, rest;
	private int displayFrame = -1;
	private PropertyReader<View> reader;
	private bool spawned;

	private void Awake()
	{
		body = GetComponent<Rigidbody>();
		view = feed.transform;
		Transform pitch = view.parent;
		yawPivot = pitch.parent;

		// Cache the authored offsets before any network pose is applied.
		mount = new Pose(transform.InverseTransformPoint(yawPivot.position),
			Quaternion.Inverse(transform.rotation) * yawPivot.rotation);
		hinge = new Pose(pitch.localPosition, pitch.localRotation);
		rest = new Pose(view.localPosition, view.localRotation);
	}

	public override void Spawned()
	{
		spawned = true;
		reader = GetPropertyReader<View>(nameof(Snapshot));
		ResetHistory();
		if (HasStateAuthority) Snapshot = MountedView();
	}

	public override void Despawned(NetworkRunner runner, bool hasState)
	{
		spawned = false;
		ResetHistory();
	}

	private void OnDisable() => ResetHistory();

	private View MountedView()
	{
		return new View
		{
			Position = yawPivot.position,
			Rotation = yawPivot.rotation,
			Pitch = aim.CurrentPitch
		};
	}

	private void ResetHistory()
	{
		anchored = false;
		count = ticks = 0;
		ResetModels();
	}

	private void ResetModels()
	{
		displayFrame = -1;
		if (view != null) view.SetLocalPositionAndRotation(rest.position, rest.rotation);
		if (turretModel != null) turretModel.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
		if (mantletModel != null) mantletModel.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
		if (barrelModel != null) barrelModel.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
	}

	// Read completed steps outside FixedUpdate. MoveRotation can already change
	// body.rotation during the motor callback, before the step is simulated.
	private void RecordHull(double time)
	{
		if (count > 0 && time <= hulls[head].Time + 0.000001) return;

		head = (head + 1) & (Capacity - 1);
		hulls[head] = new Hull { Time = time, Position = body.position, Rotation = body.rotation };
		count = Mathf.Min(count + 1, Capacity);
	}

	public void AfterTick()
	{
		if (!spawned || !isActiveAndEnabled || !HasStateAuthority) return;

		int tick = Runner.Tick.Raw;
		angles[tick & (Capacity - 1)] = new Vector2(aim.TurretYaw, aim.GunPitch);
		ticks = Mathf.Min(ticks + 1, Capacity);
		RecordHull(Time.fixedTimeAsDouble);

		// Use tick time, not frame time, when Fusion processes multiple ticks.
		double tickTime = anchorTime + (tick - anchorTick) * (double)Runner.DeltaTime;
		Snapshot = TrySample(tickTime, tickTime, out View pose) ? pose : MountedView();
	}

	private bool TrySample(double now, double tickTime, out View pose)
	{
		pose = default;
		if (!anchored || count < 2) return false;

		// Look back one step of the slower clock so both samples bracket time.
		double time = now - Mathf.Max(Time.fixedDeltaTime, Runner.DeltaTime);
		float age = (float)((tickTime - time) / Runner.DeltaTime);
		if (age < -0.001f || age > ticks - 1) return false;

		int offset = Mathf.FloorToInt(Mathf.Max(0f, age));
		int tick = Runner.Tick.Raw - offset;
		Vector2 a = angles[tick & (Capacity - 1)];
		Vector2 b = angles[(tick - 1) & (Capacity - 1)];
		float yaw = Mathf.LerpAngle(a.x, b.x, age - offset);
		float pitch = Mathf.Lerp(a.y, b.y, age - offset);

		Hull to = hulls[head];
		for (int i = 1; i < count; i++)
		{
			Hull from = hulls[(head - i) & (Capacity - 1)];
			if (time >= from.Time - 0.000001)
			{
				float t = (float)((time - from.Time) / (to.Time - from.Time));
				if (IsCut(from.Position, to.Position, from.Rotation, to.Rotation)) t = 1f;

				Vector3 pos = Vector3.Lerp(from.Position, to.Position, t);
				Quaternion rot = Quaternion.Slerp(from.Rotation, to.Rotation, t);
				pose.Position = pos + rot * mount.position;
				pose.Rotation = rot * mount.rotation * Quaternion.AngleAxis(yaw, Vector3.up);
				pose.Pitch = pitch;
				return true;
			}

			to = from;
		}
		return false;
	}

	private void ApplyView(View pose)
	{
		turretModel.SetPositionAndRotation(pose.Position, pose.Rotation);

		Vector3 pos = pose.Position + pose.Rotation * hinge.position;
		Quaternion rot = pose.Rotation * hinge.rotation * Quaternion.AngleAxis(-pose.Pitch, Vector3.right);
		view.SetPositionAndRotation(pos + rot * rest.position, rot * rest.rotation);

		// Only the renderer children move. Keep the animated parents and colliders
		// in simulation space, including the original local recoil animation.
		PlaceModel(mantletModel, pos, rot);
		PlaceModel(barrelModel, pos, rot);
		displayFrame = Time.frameCount;
	}

	private static void PlaceModel(Transform model, Vector3 pos, Quaternion rot)
	{
		Transform source = model.parent;
		model.SetPositionAndRotation(pos + rot * source.localPosition, rot * source.localRotation);
	}

	internal bool TryGetDisplayPose(Transform point, out Pose pose)
	{
		pose = default;
		if (displayFrame != Time.frameCount || point == null || point.parent != barrelModel.parent)
			return false;

		pose.position = barrelModel.TransformPoint(point.localPosition);
		pose.rotation = barrelModel.rotation * point.localRotation;
		return true;
	}

	private static bool IsCut(Vector3 a, Vector3 b, Quaternion from, Quaternion to)
	{
		// Snap across a teleport instead of sweeping through the scene.
		return (b - a).sqrMagnitude > 4f || Mathf.Abs(Quaternion.Dot(from, to)) < 0.96f;
	}

	private void LateUpdate()
	{
		if (!spawned) return;

		View pose;
		if (HasStateAuthority)
		{
			double now = Time.timeAsDouble;
			double tickTime = now - Runner.LocalAlpha * Runner.DeltaTime;
			anchorTick = Runner.Tick.Raw;
			anchorTime = tickTime;
			anchored = true;
			RecordHull(Time.fixedTimeAsDouble);
			if (!TrySample(now, tickTime, out pose))
			{
				ResetModels();
				return;
			}
		}
		else
		{
			if (!TryGetSnapshotsBuffers(out var from, out var to, out float alpha))
			{
				ResetModels();
				return;
			}

			(View a, View b) = reader.Read(from, to);
			if (IsCut(a.Position, b.Position, a.Rotation, b.Rotation)) alpha = 1f;
			pose.Position = Vector3.Lerp(a.Position, b.Position, alpha);
			pose.Rotation = Quaternion.Slerp(a.Rotation, b.Rotation, alpha);
			pose.Pitch = Mathf.Lerp(a.Pitch, b.Pitch, alpha);
		}

		ApplyView(pose);
	}
}
