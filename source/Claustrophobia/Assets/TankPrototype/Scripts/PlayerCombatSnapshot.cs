using System;
using System.Collections.Generic;
using Fusion;

public enum PlayerCombatEventKind { TargetMarked, TargetCleared, Fired, Impact }

/// <summary>Launch facts, retained unchanged on impact even across report boundaries.</summary>
public readonly struct PlayerShot
{
	public readonly int ShotId;
	public readonly int FiredTick;
	public readonly double FiredAt;
	public readonly NetworkId MarkedTarget;
	public readonly NetworkId PredictedTarget;

	internal PlayerShot(int id, int tick, double at, NetworkId marked, NetworkId predicted)
	{
		ShotId = id;
		FiredTick = tick;
		FiredAt = at;
		MarkedTarget = marked;
		PredictedTarget = predicted;
	}
}

public readonly struct PlayerCombatEvent
{
	public readonly PlayerCombatEventKind Kind;
	public readonly int Tick;
	public readonly double At;
	// Marked/cleared tank or actual enemy struck. A launch alone has no confirmed target.
	public readonly NetworkId TargetId;
	public readonly PlayerShot Shot;
	public readonly string Collider;
	public readonly string Reason;
	public readonly float Damage;
	public readonly bool Invulnerable;
	public readonly bool Destroyed;

	internal PlayerCombatEvent(PlayerCombatEventKind kind, int tick, double at, NetworkId target,
		PlayerShot shot = default, TankProjectile.Impact impact = default)
	{
		Kind = kind;
		Tick = tick;
		At = at;
		TargetId = target;
		Shot = shot;
		Collider = impact.Collider;
		Reason = impact.Reason;
		bool applied = impact.DamageOutcome == TankHealth.DamageOutcome.Applied;
		Damage = applied ? impact.Before - impact.After : 0f;
		Invulnerable = impact.DamageOutcome == TankHealth.DamageOutcome.Invulnerable;
		Destroyed = applied && impact.Before > 0f && impact.After <= 0f;
	}
}

/// <summary>Shot numbers belong to one player gun in this run. Consume Events before the next collection.</summary>
public struct PlayerCombatSnapshot
{
	public Guid RunId { get; internal set; }
	public NetworkId PlayerId { get; internal set; }
	public NetworkId MarkedTarget { get; internal set; }
	public int ShotsInFlight { get; internal set; }
	public IReadOnlyList<PlayerCombatEvent> Events { get; internal set; }
}
