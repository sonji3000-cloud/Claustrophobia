#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using Clock = System.Diagnostics.Stopwatch;
using Fusion;
using Kind = EnemyEventKind;
using State = TankCombat.CombatState;

// Times only the selected code paths. Collection ends before observers serialize the snapshot.
internal static class TankMeasurement
{
	internal enum Op
	{
		Scanned, Cleared, FireChecked, ChamberChanged, FireTraced, CombatChanged, Removed, Collect,
		Sensor, SensorTick, Lod, Combat, Attack, GunTick, Fire
	}

	internal struct Counter
	{
		public int Count;
		public long Ticks, Peak;

		internal void Add(long elapsed)
		{
			Count++;
			Ticks += elapsed;
			Peak = Math.Max(Peak, elapsed);
		}
	}

	private static readonly Counter[] counters = new Counter[(int)Op.Fire + 1];
	private static readonly bool[] enabled = new bool[counters.Length];

	internal readonly struct Scope : IDisposable
	{
		private readonly int index;
		private readonly long start;

		internal Scope(Op op)
		{
			index = (int)op;
			start = enabled[index] ? Clock.GetTimestamp() : 0;
		}

		public void Dispose()
		{
			if (start != 0) counters[index].Add(Clock.GetTimestamp() - start);
		}

		// Both totals use exactly the same elapsed ticks. Record outside the timed region.
		internal void Finish(ref Counter slot)
		{
			if (start == 0) return;
			long ticks = Clock.GetTimestamp() - start;
			counters[index].Add(ticks);
			slot.Add(ticks);
		}
	}

	internal static void Start(TankExperiment.Settings settings)
	{
		Array.Clear(counters, 0, counters.Length);
		for (int i = 0; i <= (int)Op.Collect; i++) enabled[i] = settings.Report;
		enabled[(int)Op.Sensor] = settings.Sensor;
		enabled[(int)Op.SensorTick] = settings.Sensor;
		enabled[(int)Op.Lod] = settings.Sensor && settings.PatrolLod;
		enabled[(int)Op.Combat] = settings.Combat;
		// Fire is nested in GunTick. Only Attack and GunTick are additive.
		enabled[(int)Op.Attack] = enabled[(int)Op.GunTick] = enabled[(int)Op.Fire] = settings.Weapons;
	}

	internal static void Stop() => Array.Clear(enabled, 0, enabled.Length);

	internal static void Write(StringBuilder rows, string key)
	{
		for (int i = 0; i < counters.Length; i++)
		{
			if (!enabled[i]) continue;
			Counter c = counters[i];
			rows.AppendLine($"{key}\t{(Op)i}\t{c.Count}\t{c.Ticks}\t{c.Peak}");
		}
		Array.Clear(counters, 0, counters.Length);
	}
}

// Subscribe directly to the tank, independently of EnemyReport. Keep callback order per slot.
internal sealed class TankObserver
{
	private readonly TankAI ai;
	private readonly int initialShots;
	// Raw inputs include changes intentionally omitted from the published timeline.
	private enum Input { Found, Reacquired, Lost, Combat, FireCheck, Chamber, Fired, Removed }
	private readonly List<(Input Kind, int Tick, State State, NetworkId Target, int Shot)> source = new(48);
	private readonly NetworkId player;
	private bool visible, tracking;
	private int shots, sightings, lastShotTick, enterTick, exitTick;
	private NetworkId tracked;
	private TankSensor.SightState sight;
	private UnityEngine.Vector3 lastPosition;
	internal int Scans { get; private set; }
	internal int Count => source.Count;

	internal TankObserver(TankAI tank, NetworkId playerId)
	{
		ai = tank;
		player = playerId;
		initialShots = ai.Gun.ShotCount;
		ai.Sensor.Scanned += OnScan;
		ai.Sensor.Cleared += OnClear;
		ai.Combat.StateChanged += OnCombat;
		ai.Gun.FireTraced += OnFire;
		ai.Gun.StateChanged += OnChamber;
		ai.FireChecked += OnCheck;
		ai.Removed += OnRemove;
	}

	internal void Detach()
	{
		ai.Sensor.Scanned -= OnScan;
		ai.Sensor.Cleared -= OnClear;
		ai.Combat.StateChanged -= OnCombat;
		ai.Gun.FireTraced -= OnFire;
		ai.Gun.StateChanged -= OnChamber;
		ai.FireChecked -= OnCheck;
		ai.Removed -= OnRemove;
	}

	private void Add(Input kind, NetworkId target = default, int shot = 0)
	{
		source.Add((kind, ai.Runner.Tick.Raw, ai.Combat.State, target, shot));
	}

	private void OnClear() => UpdateSight(default);
	private void OnChamber(TankGun.ChamberState state) => Add(Input.Chamber);
	private void OnCheck(TankAI tank) => Add(Input.FireCheck);
	private void OnRemove(TankAI tank) => Add(Input.Removed);

	private void OnCombat(TankCombat combat, State previous, string reason)
	{
		var target = combat.Target;
		Add(Input.Combat, target != null && target.Health != null ? target.Health.Object.Id : default);
	}

	private void OnScan(TankSensor sensor)
	{
		Scans++;
		UpdateSight(sensor.CandidateCount == 1 ? sensor.ReadCandidate(0) : default);
	}

	private void UpdateSight(TankSensor.Reading reading)
	{
		sight = reading.State;
		bool value = sight == TankSensor.SightState.Visible;
		if (value) lastPosition = reading.SeenPosition;
		if (value && !visible) Add(++sightings == 1 ? Input.Found : Input.Reacquired, player);
		if (!value && visible) Add(Input.Lost, player);
		visible = value;
	}

	private void OnFire(TankGun gun, TankGun.FireTrace trace, int request, string reason)
	{
		if (trace != TankGun.FireTrace.Fired) return;
		Add(Input.Fired, ai.TargetHealth != null ? ai.TargetHealth.Object.Id : default, gun.ShotCount);
		lastShotTick = ai.Runner.Tick.Raw;
		shots++;
	}

	// The single-target arena starts in patrol. Only acquisition starts a new pursuit.
	internal int Verify(in EnemySnapshot snap, StringBuilder rows, string key, int startTick)
	{
		int errors = 0, index = 0;
		var events = snap.Events;
		void Expect(Kind kind, int tick, NetworkId target, int shot = 0)
		{
			if (index >= events.Count)
			{
				errors++;
				return;
			}
			EnemyEvent e = events[index++];
			if (e.Kind != kind || e.Tick != tick || e.TargetId != target || e.ShotId != shot) errors++;
			if (e.Kind == Kind.Fired && e.Sight != TankSensor.SightState.Visible) errors++;
		}

		for (int i = 0; i < source.Count; i++)
		{
			var (kind, tick, state, target, shot) = source[i];
			rows.AppendLine($"{key}\t{i}\t{tick - startTick}\t{kind}\t{state}\t{target}\t{shot}");
			switch (kind)
			{
				case Input.Found: Expect(Kind.Found, tick, player); break;
				case Input.Reacquired: Expect(Kind.Reacquired, tick, player); break;
				case Input.Lost: Expect(Kind.Lost, tick, player); break;
				case Input.Fired: Expect(Kind.Fired, tick, target, shot); break;
				case Input.Combat:
				case Input.Removed:
					bool leave = kind == Input.Removed || state is State.Idle or State.ReturnToPatrol
						or State.ForcedMove or State.Retreat or State.Patrol or State.CheckAfterHit;
					if (tracking && (leave || tracked != target))
					{
						Expect(Kind.Disengaged, tick, tracked);
						exitTick = tick;
						tracking = false;
						tracked = default;
					}
					if (!tracking && !leave && state is State.StopAndFire or State.Approach)
					{
						Expect(Kind.Engaged, tick, target);
						tracking = true;
						tracked = target;
						enterTick = tick;
					}
					if (kind == Input.Removed) Expect(Kind.Removed, tick, target);
					break;
			}
		}

		if (index != events.Count || snap.Shots != shots || shots != ai.Gun.ShotCount - initialShots) errors++;
		if (shots > 0 && (snap.LastShotTick != lastShotTick || snap.LastShotId != ai.Gun.ShotCount)) errors++;
		if (snap.CombatState != ai.Combat.State || snap.IsVisible != visible || snap.Sight != sight) errors++;
		if (snap.Sightings != sightings || snap.LastSeenPosition != lastPosition) errors++;
		if (snap.IsEngaged != tracking || snap.EngagementTargetId != tracked
			|| snap.EngagementStartTick != enterTick || snap.EngagementEndTick != exitTick) errors++;
		if (snap.CanFire != (ai.HasLiveTarget && ai.LastFireCheck == TankAI.FireCheck.Ready
			&& ai.Gun.State == TankGun.ChamberState.Ready)) errors++;
		source.Clear();
		Scans = 0;
		return errors;
	}
}
#endif
