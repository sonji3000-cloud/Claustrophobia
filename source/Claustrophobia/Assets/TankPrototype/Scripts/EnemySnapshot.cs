using System.Collections.Generic;
using Fusion;
using UnityEngine;
using FireCheck = TankAI.FireCheck;

public enum EnemyEventKind { Found, Reacquired, Lost, Engaged, Disengaged, Fired, Removed }
public enum EngagementEnd { None, TrackingEnded, Retreat, ForcedMove, Destroyed, TargetChanged, Removed }

/// <summary>One change at its original simulation tick, in callback order within this tank.</summary>
public readonly struct EnemyEvent
{
	public readonly EnemyEventKind Kind;
	public readonly int Tick;
	public readonly double At;
	public readonly TankSensor.SightState Sight;
	public readonly Vector3 LastSeenPosition;
	public readonly double LastSeenAt;
	public readonly TankCombat.CombatState CombatState;
	public readonly int EngagementId;
	public readonly EngagementEnd EndReason;
	public readonly int ShotId;
	public readonly NetworkId TargetId;
	public readonly string Reason;

	internal EnemyEvent(EnemyEventKind kind, int tick, double at, in EnemySnapshot state, string reason,
		EngagementEnd endReason = EngagementEnd.None)
	{
		Kind = kind;
		Tick = tick;
		At = at;
		Sight = state.Sight;
		LastSeenPosition = state.LastSeenPosition;
		LastSeenAt = state.LastSeenAt;
		CombatState = state.CombatState;
		EngagementId = kind == EnemyEventKind.Fired ? state.LastShotEngagementId
			: state.IsEngaged || kind == EnemyEventKind.Disengaged ? state.EngagementId : 0;
		EndReason = endReason;
		ShotId = kind == EnemyEventKind.Fired ? state.LastShotId : 0;
		TargetId = kind switch
		{
			EnemyEventKind.Fired => state.LastShotTargetId,
			EnemyEventKind.Engaged or EnemyEventKind.Disengaged => state.EngagementTargetId,
			EnemyEventKind.Found or EnemyEventKind.Reacquired or EnemyEventKind.Lost => state.PlayerId,
			_ => state.CombatTargetId
		};
		Reason = reason;
	}
}

/// <summary>Values at collection time. Consume Events before the next collection reuses its buffer.</summary>
public struct EnemySnapshot
{
	public int Slot { get; internal set; }
	public NetworkId Id { get; internal set; }
	public NetworkId PlayerId { get; internal set; }
	public string Name { get; internal set; }
	public bool IsStationary { get; internal set; }
	public bool Removed { get; internal set; }
	public bool RemembersPlayer { get; internal set; }
	public IReadOnlyList<EnemyEvent> Events { get; internal set; }

	public TankSensor.SightState Sight { get; internal set; }
	public string Blocker { get; internal set; }
	public bool IsVisible => Sight == TankSensor.SightState.Visible;
	public bool HasSeen => Sightings > 0;
	public double LastScanAt { get; internal set; }

	public int Sightings { get; internal set; }
	public int Losses => Sightings - (IsVisible ? 1 : 0);
	public double FirstSeenAt { get; internal set; }
	public double AcquiredAt { get; internal set; }
	public double LastSeenAt { get; internal set; }
	public Vector3 LastSeenPosition { get; internal set; }
	public double LostAt { get; internal set; }
	public TankSensor.SightState LossReason { get; internal set; }
	public string LossBlocker { get; internal set; }

	// On a mid-round bind we only know how long we have observed the current state.
	public bool HasCombat => StateSince >= 0d;
	public TankCombat.CombatState CombatState { get; internal set; }
	public TankCombat.CombatState PreviousState { get; internal set; }
	public double StateSince { get; internal set; }
	public int StateTick { get; internal set; }
	public int StateChanges { get; internal set; }
	public string StateReason { get; internal set; }
	public string CombatTarget { get; internal set; }
	public NetworkId CombatTargetId { get; internal set; }

	public bool IsEngaged { get; internal set; }
	// Numbered per tank since binding. An exit retains the ID of the interval it closes.
	public int EngagementId { get; internal set; }
	public NetworkId EngagementTargetId { get; internal set; }
	public int EngagementStartTick { get; internal set; }
	public int EngagementEndTick { get; internal set; }
	public EngagementEnd LastEngagementEnd { get; internal set; }

	public string FireTarget { get; internal set; }
	public NetworkId FireTargetId { get; internal set; }
	public FireCheck FireState { get; internal set; }
	public bool CanFire => FireState == FireCheck.Ready;
	public string FireBlockReason { get; internal set; }

	// The last completed test is independent of the current firing state.
	public FireCheck LastCheck { get; internal set; }
	public double LastCheckAt { get; internal set; }
	public int LastCheckTick { get; internal set; }

	public int Shots { get; internal set; }
	public int LastShotId { get; internal set; }
	public int LastShotEngagementId { get; internal set; }
	public int LastShotTick { get; internal set; }
	public double FirstShotAt { get; internal set; }
	public double LastShotAt { get; internal set; }
	public string LastShotTarget { get; internal set; }
	public NetworkId LastShotTargetId { get; internal set; }
}
