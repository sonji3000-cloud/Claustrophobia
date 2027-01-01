using System.Collections.Generic;
using Fusion;
using Kind = PlayerCombatEventKind;

/// <summary>One host binding, one player gun. Only shots fired during this binding can complete here.</summary>
internal sealed class PlayerCombatReport
{
	private readonly TankDirector director;
	private readonly TankGun gun;
	private readonly TankPingSync ping;
	private readonly Dictionary<TankHealth, NetworkId> enemies;
	private readonly Dictionary<int, PlayerShot> inFlight = new(4);
	private List<PlayerCombatEvent> pending = new(8);
	private List<PlayerCombatEvent> published = new(8);
	private PlayerCombatSnapshot state;
	private int lastShot;

	internal bool HasPending => pending.Count != 0;
	internal NetworkId MarkedTarget => state.MarkedTarget;

	internal PlayerCombatReport(TankDirector director, TankGun gun, TankPingSync ping, int capacity)
	{
		this.director = director;
		this.gun = gun;
		this.ping = ping;
		enemies = new Dictionary<TankHealth, NetworkId>(capacity);
		state.RunId = director.RunId;
		state.PlayerId = director.Player.Object.Id;

		if (gun != null)
		{
			lastShot = gun.ShotCount;
			gun.FireTraced += OnFire;
			gun.ImpactTraced += OnImpact;
		}

		if (ping != null)
		{
			state.MarkedTarget = ping.MarkedTarget;
			ping.TargetChanged += OnTargetChanged;
		}
	}

	// ResolveDamage may raise Died and remove the enemy report before the gun reports the hit.
	internal void Register(TankAI ai) => enemies[ai.Health] = ai.Object.Id;

	internal void Unbind()
	{
		if (gun != null)
		{
			gun.FireTraced -= OnFire;
			gun.ImpactTraced -= OnImpact;
		}
		if (ping != null) ping.TargetChanged -= OnTargetChanged;
	}

	internal PlayerCombatSnapshot Collect()
	{
		(published, pending) = (pending, published);
		pending.Clear();
		state.ShotsInFlight = inFlight.Count;
		state.Events = published;
		return state;
	}

	private void Record(in PlayerCombatEvent item)
	{
		pending.Add(item);
		director.Tracker.Record(in item);
	}

	private void OnTargetChanged(NetworkId target)
	{
		NetworkId previous = state.MarkedTarget;
		state.MarkedTarget = target;
		if (previous.IsValid && previous != target)
			Record(new PlayerCombatEvent(Kind.TargetCleared, director.Tick, director.Elapsed, previous));
		if (target.IsValid)
			Record(new PlayerCombatEvent(Kind.TargetMarked, director.Tick, director.Elapsed, target));
	}

	private NetworkId EnemyId(TankHealth health) =>
		health != null && enemies.TryGetValue(health, out NetworkId id) ? id : default;

	private void OnFire(TankGun source, TankGun.FireTrace trace, int request, string reason)
	{
		if (trace != TankGun.FireTrace.Fired || source.ShotCount == lastShot) return;

		lastShot = source.ShotCount;
		TankPrediction prediction = source.LastProjectile.LaunchPrediction;
		NetworkId predicted = prediction.HasHit && prediction.Collider != null
			? EnemyId(prediction.Collider.GetComponentInParent<TankHealth>()) : default;

		var shot = new PlayerShot(lastShot, director.Tick, director.Elapsed, state.MarkedTarget, predicted);
		inFlight.Add(lastShot, shot);
		Record(new PlayerCombatEvent(Kind.Fired, shot.FiredTick, shot.FiredAt, default, shot));
	}

	private void OnImpact(TankGun source, TankProjectile.Impact impact)
	{
		if (!inFlight.TryGetValue(impact.Shot, out PlayerShot shot)) return;

		inFlight.Remove(impact.Shot);
		Record(new PlayerCombatEvent(Kind.Impact, director.Tick, director.Elapsed,
			EnemyId(impact.Health), shot, impact));
	}
}
