using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject), typeof(TankCrewRegistry))]
public sealed class TankPingSync : NetworkBehaviour
{
	public enum Kind { None, Ground, Target }

	public struct PingState : INetworkStruct
	{
		public Kind Type;
		public Vector3 Point;
		public NetworkId Target;
	}

	[SerializeField] private LayerMask groundMask;

	[Networked] private PingState CurrentPing { get; set; }

	private TankCrewRegistry crew;
	private TankTarget cachedTarget;

	private bool IsSpawned => Object != null && Object.IsValid;
	internal NetworkId MarkedTarget => IsSpawned && CurrentPing.Type == Kind.Target ? CurrentPing.Target : default;
	internal event System.Action<NetworkId> TargetChanged;

	private void Awake() => crew = GetComponent<TankCrewRegistry>();

	public override void Despawned(NetworkRunner runner, bool hasState)
	{
		cachedTarget = null;
		TargetChanged?.Invoke(default);
	}

	internal bool RequestGround(Vector3 point) => Request(new PingState { Type = Kind.Ground, Point = point });

	internal bool RequestTarget(NetworkId target) => Request(new PingState { Type = Kind.Target, Target = target });

	internal bool RequestClear() => Request(new PingState { Type = Kind.None });

	private bool Request(PingState ping)
	{
		if (!IsSpawned || !Runner.IsRunning || !crew.CanCommand(Runner.LocalPlayer)) return false;

		RpcInvokeInfo result = RPC_RequestPing(ping);
		return result.LocalInvokeResult == RpcLocalInvokeResult.Invoked
			|| result.SendMessageResult == RpcSendMessageResult.Sent;
	}

	[Rpc(RpcSources.All, RpcTargets.StateAuthority, HostMode = RpcHostMode.SourceIsHostPlayer)]
	private RpcInvokeInfo RPC_RequestPing(PingState request, RpcInfo info = default)
	{
		if (!IsSpawned || !HasStateAuthority || !crew.CanCommand(info.Source)) return default;

		if (request.Type == Kind.None)
			Clear();
		else if (request.Type == Kind.Ground && TryGetGroundPoint(request.Point, out Vector3 point))
			SetPing(new PingState { Type = Kind.Ground, Point = point });
		else if (request.Type == Kind.Target && ResolveTarget(request.Target) != null)
			SetPing(new PingState { Type = Kind.Target, Target = request.Target });

		return default;
	}

	private bool TryGetGroundPoint(Vector3 requested, out Vector3 point)
	{
		point = default;
		if (!float.IsFinite(requested.x) || !float.IsFinite(requested.y) || !float.IsFinite(requested.z))
			return false;

		const float tolerance = .5f;
		PhysicsScene world = gameObject.scene.GetPhysicsScene();
		if (!world.Raycast(requested + Vector3.up * tolerance, Vector3.down, out RaycastHit hit,
			tolerance * 2f, groundMask, QueryTriggerInteraction.Ignore)) return false;

		point = hit.point;
		return true;
	}

	internal bool TryGetGround(out Vector3 point)
	{
		point = default;
		if (!IsSpawned || CurrentPing.Type != Kind.Ground) return false;

		point = CurrentPing.Point;
		return true;
	}

	internal bool TryGetTarget(out TankTarget target)
	{
		target = IsSpawned && CurrentPing.Type == Kind.Target ? ResolveTarget(CurrentPing.Target) : null;
		return target != null;
	}

	private TankTarget ResolveTarget(NetworkId id)
	{
		if (cachedTarget != null && cachedTarget.CanTarget && cachedTarget.Health.Object != null
			&& cachedTarget.Health.Object.IsValid && cachedTarget.Health.Object.Id == id) return cachedTarget;

		if (!id.IsValid || !Runner.TryFindObject(id, out NetworkObject obj)
			|| !obj.TryGetComponent(out TankTarget target) || !target.IsEnemy || !target.CanTarget) return null;

		cachedTarget = target;
		return target;
	}

	internal void Clear()
	{
		if (IsSpawned && HasStateAuthority) SetPing(default);
	}

	private void SetPing(PingState ping)
	{
		// Only approved changes reach this point. A fresh mark on the same tank is still an action.
		bool wasTarget = CurrentPing.Type == Kind.Target;
		CurrentPing = ping;
		if (wasTarget || ping.Type == Kind.Target) TargetChanged?.Invoke(ping.Target);
	}

	public override void FixedUpdateNetwork()
	{
		if (!HasStateAuthority || CurrentPing.Type != Kind.Target) return;

		if (ResolveTarget(CurrentPing.Target) == null) Clear();
	}
}
