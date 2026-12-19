using System.Collections.Generic;
using Fusion;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject))]
public sealed class StreetPropSync : NetworkBehaviour
{
	private const int MovingCount = 19;
	private const int PropCount = 121;

	// The serialized order is the shared ID. Moving props occupy the first slots.
	[SerializeField] private CarentanDrive drive;
	[SerializeField] private StreetProp[] moving;
	[SerializeField] private StreetProp[] obstacles;

	private struct Motion : INetworkStruct
	{
		public Vector3 Position;
		public Quaternion Rotation;
	}

	private struct Impact : INetworkStruct
	{
		public int FirstTick;
		public Vector2 Launch;
	}

	[Networked, Capacity(MovingCount)]
	private NetworkArray<Motion> Motions => default;

	[Networked, Capacity(PropCount), OnChangedRender(nameof(OnImpactsChanged))]
	private NetworkArray<Impact> Impacts => default;

	private readonly List<(int Slot, Vector2 Launch)> pending = new(16);
	private readonly List<TankMotor> tanks = new(8);
	private ArrayReader<Motion> reader;

	internal bool IsHost { get; private set; }

	private void Awake()
	{
		for (int i = 0; i < moving.Length; i++) moving[i].Bind(this, i);
		for (int i = 0; i < obstacles.Length; i++) obstacles[i].Bind(this, MovingCount + i);
	}

	public override void Spawned()
	{
		IsHost = HasStateAuthority && Runner.IsServer;
		if (IsHost)
		{
			CaptureMotion();
			return;
		}

		reader = GetArrayReader<Motion>(nameof(Motions));
		foreach (StreetProp prop in moving) prop.MakeProxy();
		ShowMotion(Motions, Motions, 1f);
		ShowImpacts(true);
	}

	public override void Despawned(NetworkRunner runner, bool hasState)
	{
		IsHost = false;
		pending.Clear();
		tanks.Clear();
	}

	// Unity contacts can arrive between Fusion ticks. Only commit them during simulation.
	internal void Report(int slot, Vector3 velocity)
	{
		if (IsHost) pending.Add((slot, new Vector2(velocity.x, velocity.z)));
	}

	public override void FixedUpdateNetwork()
	{
		if (!IsHost || !Runner.IsForward) return;

		foreach (var change in pending)
		{
			Impact state = Impacts[change.Slot];
			if (state.FirstTick == 0) state.FirstTick = Runner.Tick.Raw;
			if (change.Launch != Vector2.zero) state.Launch = change.Launch;
			Impacts.Set(change.Slot, state);
		}
		pending.Clear();
		CaptureMotion();
	}

	private void CaptureMotion()
	{
		for (int i = 0; i < moving.Length; i++)
		{
			Rigidbody body = moving[i].Body;
			Motion last = Motions[i];
			Vector3 pos = body.position;
			Quaternion rot = body.rotation;
			if (pos.Equals(last.Position) && rot.Equals(last.Rotation)) continue;

			Motions.Set(i, new Motion { Position = pos, Rotation = rot });
		}
	}

	private void OnImpactsChanged()
	{
		if (!IsHost) ShowImpacts(false);
	}

	private void ShowImpacts(bool initial)
	{
		// CarentanDrive normally registers the AI tanks as it spawns them on the host.
		tanks.Clear();
		Runner.GetAllBehaviours(tanks);
		foreach (TankMotor tank in tanks) drive.RegisterTank(tank.gameObject);

		for (int i = 0; i < PropCount; i++)
		{
			Impact hit = Impacts[i];
			if (hit.FirstTick == 0) continue;

			StreetProp prop = i < MovingCount ? moving[i] : obstacles[i - MovingCount];
			if (prop == null || prop.Changed) continue;

			// Use the host's final pose before detaching the boards.
			if (i < MovingCount && prop.IsCrate)
			{
				Motion final = Motions[i];
				prop.transform.SetPositionAndRotation(final.Position, final.Rotation);
			}

			// A guest's predicted tick can be ahead of the host.
			float elapsed = Mathf.Max(0, Runner.LatestServerTick.Raw - hit.FirstTick) * Runner.DeltaTime;
			prop.ShowImpact(hit.Launch, elapsed, initial);
		}
	}

	public override void Render()
	{
		if (IsHost) return;
		if (TryGetSnapshotsBuffers(out var from, out var to, out float alpha))
			ShowMotion(reader.Read(from), reader.Read(to), alpha);
		else
			ShowMotion(Motions, Motions, 1f);
	}

	private void ShowMotion(NetworkArrayReadOnly<Motion> from, NetworkArrayReadOnly<Motion> to, float alpha)
	{
		for (int i = 0; i < moving.Length; i++)
		{
			StreetProp prop = moving[i];
			if (prop.IsCrate && prop.Changed) continue;

			Motion a = from[i];
			Motion b = to[i];
			Vector3 pos = Vector3.Lerp(a.Position, b.Position, alpha);
			Quaternion rot = Quaternion.Slerp(a.Rotation, b.Rotation, alpha);
			Transform target = prop.transform;
			target.GetPositionAndRotation(out Vector3 oldPos, out Quaternion oldRot);
			if (!oldPos.Equals(pos) || !oldRot.Equals(rot)) target.SetPositionAndRotation(pos, rot);
		}
	}
}
