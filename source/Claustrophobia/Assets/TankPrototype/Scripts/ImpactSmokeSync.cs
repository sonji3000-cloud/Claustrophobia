using System.Collections.Generic;
using Fusion;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject))]
public sealed class ImpactSmokeSync : NetworkBehaviour
{
	private static readonly Dictionary<NetworkRunner, ImpactSmokeSync> sessions = new();

	[SerializeField] private ImpactSmokePool smokePool;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetSessions() => sessions.Clear();

	public override void Spawned()
	{
		if (HasStateAuthority && Runner.IsServer) sessions[Runner] = this;
	}

	public override void Despawned(NetworkRunner runner, bool hasState)
	{
		if (sessions.TryGetValue(runner, out ImpactSmokeSync sync) && sync == this)
			sessions.Remove(runner);
	}

	internal static void Broadcast(NetworkRunner runner, Vector3 point)
	{
		if (runner != null && runner.IsRunning && sessions.TryGetValue(runner, out ImpactSmokeSync sync)
			&& sync != null && sync.Object != null && sync.Object.IsValid && sync.HasStateAuthority)
			sync.RPC_PlaySmoke(point);
	}

	[Rpc(RpcSources.StateAuthority, RpcTargets.All)]
	private void RPC_PlaySmoke(Vector3 point)
	{
		if (smokePool != null) smokePool.Play(point);
	}
}
