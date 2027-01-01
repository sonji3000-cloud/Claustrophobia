using System;
using Fusion;

public enum ThreatState { None, Tracking, Attacking, Retreating }
public enum AttackRelation { None, EnemyOnly, PlayerOnly, Mutual }

[Flags]
public enum PlayerEvidence { None = 0, Marked = 1, PredictedShot = 2, Hit = 4, Destroyed = 8 }

/// <summary>One enemy. Inactive rows retain the last interaction, never an active threat.</summary>
public struct EngagementState
{
	public NetworkId EnemyId { get; internal set; }
	public string Name { get; internal set; }
	public int EngagementId { get; internal set; }
	public int TeamId { get; internal set; }
	public bool IsEngaged { get; internal set; }
	public bool Removed { get; internal set; }
	public bool Retreating { get; internal set; }
	public EngagementEnd EndReason { get; internal set; }
	public double StartedAt { get; internal set; }
	public double EndedAt { get; internal set; }

	public PlayerEvidence Evidence { get; internal set; }
	public double LastMarkedAt { get; internal set; }
	public double LastEnemyShotAt { get; internal set; }
	public double LastPlayerShotAt { get; internal set; }
	public double LastPlayerHitAt { get; internal set; }
	public bool AfterRetreat { get; internal set; }
	public bool EnemyFired { get; internal set; }
	public bool PlayerHit => (Evidence & PlayerEvidence.Hit) != 0;
	public bool IsMarked => (Evidence & PlayerEvidence.Marked) != 0;

	public ThreatState Threat => !IsEngaged
		? Retreating ? ThreatState.Retreating : ThreatState.None
		: EnemyFired ? ThreatState.Attacking : ThreatState.Tracking;

	// A marker and a ballistic prediction are evidence, not confirmed hits.
	public AttackRelation Relation => EnemyFired
		? PlayerHit ? AttackRelation.Mutual : AttackRelation.EnemyOnly
		: PlayerHit ? AttackRelation.PlayerOnly : AttackRelation.None;

	// The gun numbers shots monotonically. Keep the two boundaries even when the
	// intended target was unknown at launch and only becomes known on impact.
	internal int ShotAtExit;
	internal int PreviousExitShot;
	internal bool PlayerActedAfterExit;
	internal int HitTick;
	internal int PredictionTick;
}

/// <summary>Active counts and totals for the current or most recently closed team interval.</summary>
public struct TeamEngagement
{
	public int Id { get; internal set; }
	public double At { get; internal set; }
	public double StartedAt { get; internal set; }
	public double EndedAt { get; internal set; }
	public bool IsEngaged => ThreatCount > 0;
	public double Duration => Id == 0 ? 0d : (IsEngaged ? At : EndedAt) - StartedAt;
	public double OverlapTime { get; internal set; }
	public double AttackTime { get; internal set; }
	public double AttackOverlapTime { get; internal set; }
	public int ThreatCount { get; internal set; }
	public int AttackerCount { get; internal set; }
	public int PlayerAttackCount { get; internal set; }
	public int MutualAttackCount { get; internal set; }
	public int AttackCount => AttackerCount + PlayerAttackCount - MutualAttackCount;
	public int PeakCount { get; internal set; }
	public int JoinedCount { get; internal set; }
	public int RejoinedCount { get; internal set; }

	// These observation times span the run, including isolated actions outside an interval.
	public double LastContactAt { get; internal set; }
	public double LastEnemyShotAt { get; internal set; }
	public double LastPlayerShotAt { get; internal set; }
	public double LastPlayerHitAt { get; internal set; }
}

public enum EngagementAction
{
	Enter, Join, Return, Leave, Remove, EnemyFire, Mark, ClearMark, PlayerFire, Hit, Miss, Retreat, StopRetreat
}

/// <summary>Recent evidence for the inspector. Slot -1 means no identified enemy.</summary>
public struct EngagementChange
{
	public EngagementAction Action { get; internal set; }
	public int Slot { get; internal set; }
	public int Tick { get; internal set; }
	public double At { get; internal set; }
	public int EngagementId { get; internal set; }
	public EngagementEnd EndReason { get; internal set; }
	public int ShotId { get; internal set; }
	public double FiredAt { get; internal set; }
	public bool Destroyed { get; internal set; }
	public bool Late { get; internal set; }
	public bool AfterRetreat { get; internal set; }
}
