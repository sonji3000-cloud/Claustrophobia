using UnityEditor;
using UnityEngine;
using FireCheck = TankAI.FireCheck;
using State = TankCombat.CombatState;

[CustomEditor(typeof(TankDirector))]
public sealed class TankDirectorEditor : Editor
{
	private enum View { All, Combat, Sight, Fire, Events }
	private static readonly string[] Tabs = { "전체", "전투", "관측", "사격", "사건" };
	private View view;

	public override bool RequiresConstantRepaint() => EditorApplication.isPlaying;

	public override void OnInspectorGUI()
	{
		var director = (TankDirector)target;
		serializedObject.Update();
		using (new EditorGUI.DisabledScope(director.IsActive))
			EditorGUILayout.PropertyField(serializedObject.FindProperty("reportInterval"), new GUIContent("보고 주기 (초)"));
		serializedObject.ApplyModifiedProperties();

		if (!director.IsActive && director.SlotCount == 0)
		{
			EditorGUILayout.HelpBox("호스트에서 전투를 시작하면 보고를 수집합니다. 배치 시험은 0키로 시작합니다.", MessageType.Info);
			return;
		}

		if (director.IsActive)
		{
			EditorGUILayout.LabelField("호스트 틱 / 경과 시간", $"{director.Tick} / {director.Elapsed:F3}초");
			EditorGUILayout.LabelField("다음 보고", $"{director.NextReportAt:F3}초  ({Mathf.Max(0f, (float)(director.NextReportAt - director.Elapsed)):F2}초 남음)");
			EditorGUILayout.LabelField("현재 등록", $"{director.Count}대");
			if (director.ReportCount == 0)
			{
				EditorGUILayout.HelpBox("첫 보고 대기 중", MessageType.Info);
				return;
			}
		}
		else EditorGUILayout.HelpBox("수집 종료 · 마지막 보고를 표시합니다.", MessageType.Info);

		int visible = 0;
		int count = 0;
		for (int i = 0; i < director.SlotCount; i++)
		{
			if (!director.TryGetSnapshot(i, out var tank) || tank.Removed) continue;
			count++;
			if (tank.IsVisible) visible++;
		}

		string label = director.IsFinal ? "종료 전 잔여 보고" : $"정기 보고 #{director.ReportCount}";
		EditorGUILayout.LabelField(label, $"{director.LastReportAt:F3}초  ·  {director.LastReportTick}틱", EditorStyles.boldLabel);
		EditorGUILayout.LabelField("보고 당시 관측", $"{visible}대 / {count}대");
		view = (View)GUILayout.Toolbar((int)view, Tabs);

		for (int i = 0; i < director.SlotCount; i++)
			if (director.TryGetSnapshot(i, out var report)) DrawReport(in report, director.LastReportAt);

		if (director.IsActive)
			EditorGUILayout.LabelField("판 ID", director.RunId.ToString("N"), EditorStyles.miniLabel);
	}

	private void DrawReport(in EnemySnapshot report, double now)
	{
		using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
		{
			Rect heading = EditorGUILayout.GetControlRect();
			Color color = report.IsVisible ? new Color(.25f, .8f, .52f)
				: report.HasSeen ? new Color(1f, .65f, .18f) : Color.gray;
			EditorGUI.DrawRect(new Rect(heading.x, heading.y + 2, 4, heading.height - 4), color);
			heading.xMin += 9;
			EditorGUI.LabelField(heading, $"{report.Name}   {Status(report)}", EditorStyles.boldLabel);

			string slot = report.IsStationary ? $"슬롯 {report.Slot} (고정)" : $"슬롯 {report.Slot}";
			EditorGUILayout.LabelField(slot, $"{report.Id}  ·  이번 보고 {report.Events.Count}건");
			if (view == View.Events)
			{
				for (int i = 0; i < report.Events.Count; i++)
				{
					EnemyEvent item = report.Events[i];
					EditorGUILayout.LabelField($"{item.At:F3}초  ·  {item.Tick}틱   {Describe(item)}", EditorStyles.wordWrappedLabel);
				}
				return;
			}

			if (view is View.All or View.Combat) DrawCombat(report, now);
			if (view is View.All or View.Fire) DrawFire(report, now);
			if (view is View.Combat or View.Fire) return;

			string state = report.LastScanAt < 0d ? "검사 대기"
				: $"{TankSensorEditor.StateText(report.Sight)}  ({report.LastScanAt:F3}초)";
			EditorGUILayout.LabelField("최근 센서 판정", state);
			if (report.Blocker != null)
				EditorGUILayout.LabelField(report.IsVisible ? "부분 가림" : "가림 물체", report.Blocker);

			if (!report.HasSeen) return;

			EditorGUILayout.LabelField("마지막 목격 위치", report.LastSeenPosition.ToString("F2"));
			EditorGUILayout.LabelField("마지막 목격 시각", $"{report.LastSeenAt:F3}초  ({now - report.LastSeenAt:F1}초 전)");
			if (!report.IsVisible)
			{
				EditorGUILayout.LabelField("개별 전차의 기억", report.RemembersPlayer ? "유지 중" : "없음 · 지휘관 기록 유지");
			}

			EditorGUILayout.LabelField("최초 발견", $"{report.FirstSeenAt:F3}초");
			if (report.Sightings > 1)
				EditorGUILayout.LabelField($"최근 재발견 (총 {report.Sightings - 1}회)", $"{report.AcquiredAt:F3}초");
			if (report.Losses == 0) return;

			string reason = TankSensorEditor.StateText(report.LossReason);
			EditorGUILayout.LabelField($"최근 상실 (총 {report.Losses}회)", $"{report.LostAt:F3}초  {reason}");
			if (report.LossBlocker != null && report.LossBlocker != report.Blocker)
				EditorGUILayout.LabelField("상실 당시 가림 물체", report.LossBlocker);
		}
	}

	private static void DrawFire(in EnemySnapshot report, double now)
	{
		FireCheck check = report.FireState;
		string target = report.FireTarget;
		string status = check switch
		{
			FireCheck.Unknown => target == null ? "미판정 · 대상 없음" : "미판정",
			FireCheck.Waiting => "검사 대기",
			FireCheck.Ready => "가능 · 발사 요청",
			_ => "불가 · " + CheckText(check)
		};
		EditorGUILayout.LabelField("보고 당시 사격", status, EditorStyles.boldLabel);
		EditorGUILayout.LabelField("사격 대상", target ?? "없음");

		string chamber = ChamberText(report.Chamber);
		string aim = check switch
		{
			FireCheck.Unknown or FireCheck.Reloading or FireCheck.Waiting => "미판정",
			FireCheck.Aiming => "조준 중",
			FireCheck.AimBlocked => "조준 불가",
			_ => "조준 완료"
		};
		EditorGUILayout.LabelField("약실 / 조준", $"{chamber} / {aim}");
		if (check is FireCheck.AimBlocked or FireCheck.GunBlocked)
			EditorGUILayout.LabelField(report.FireBlockReason, EditorStyles.wordWrappedLabel);

		string last = report.LastCheckAt < 0d ? "기록 없음"
			: $"{CheckText(report.LastCheck)} · {report.LastCheckAt:F3}초 ({report.LastCheckTick}틱)";
		EditorGUILayout.LabelField("최근 사격 검사", last);

		if (report.Shots == 0)
		{
			EditorGUILayout.LabelField("실제 발사", "0발");
			return;
		}

		string name = report.LastShotTarget ?? "대상 없음";
		EditorGUILayout.LabelField($"실제 발사 · {report.Shots}발", $"#{report.LastShotId}  {name}");
		EditorGUILayout.LabelField("마지막 발사", $"{report.LastShotAt:F3}초 ({report.LastShotTick}틱) · {now - report.LastShotAt:F1}초 전");
		if (report.Shots > 1)
			EditorGUILayout.LabelField("최초 발사", $"{report.FirstShotAt:F3}초");
	}

	private static string ChamberText(TankGun.ChamberState state) => state switch
	{
		TankGun.ChamberState.EmptyOpen => "개방 · 비어 있음",
		TankGun.ChamberState.EmptyClosed => "폐쇄 · 비어 있음",
		TankGun.ChamberState.LoadedOpen => "장전 · 개방",
		TankGun.ChamberState.Ready => "장전 완료",
		_ => "발사 후 복구 중"
	};

	private static string CheckText(FireCheck check) => check switch
	{
		FireCheck.Waiting => "검사 대기",
		FireCheck.Reloading => "재장전 중",
		FireCheck.Aiming => "조준 중",
		FireCheck.AimBlocked => "조준 불가",
		FireCheck.GunBlocked => "주포 조건 미충족",
		FireCheck.Obstructed => "사선 차단",
		FireCheck.Miss => "예상 명중 없음",
		FireCheck.Ready => "발사 가능",
		FireCheck.RequestFailed => "발사 요청 실패",
		_ => "미확인"
	};

	private static void DrawCombat(in EnemySnapshot report, double now)
	{
		if (!report.HasCombat)
		{
			EditorGUILayout.LabelField("전투 상태", "개별 전투 FSM 없음");
			return;
		}

		bool changed = report.StateChanges > 0;
		string state = StateText(report.CombatState);
		EditorGUILayout.LabelField("전투 상태", $"{state}  ({now - report.StateSince:F2}초)", EditorStyles.boldLabel);
		EditorGUILayout.LabelField($"이전 상태 · 전환 {report.StateChanges}회",
			changed ? StateText(report.PreviousState) : "등록 시점부터 관찰");
		EditorGUILayout.LabelField(changed ? "최근 전환" : "기록 시작",
			$"{report.StateSince:F3}초  ·  {report.StateTick}틱");

		string target = report.CombatTarget;
		string label = report.CombatState == State.ReturnToPatrol ? "복귀 전 대상" : "전투 대상";
		EditorGUILayout.LabelField(label, target ?? "없음");
		if (changed)
			EditorGUILayout.LabelField($"전환 사유  {report.StateReason}", EditorStyles.wordWrappedLabel);
	}

	private static string StateText(State state) => state switch
	{
		State.Idle => "대기",
		State.Patrol => "순찰",
		State.Approach => "접근",
		State.StopAndFire => "정지 및 사격 시도",
		State.WaitForSight => "시야 회복 대기",
		State.MoveToLastSeen => "마지막 목격점 이동",
		State.CheckSurroundings => "주변 수색",
		State.ReturnToPatrol => "순찰 복귀",
		State.Reposition => "사격 위치 변경",
		State.ForcedMove => "강제 이동",
		State.Retreat => "퇴각",
		State.CheckAfterHit => "피격 후 주변 확인",
		State.BackOff => "근거리 후진",
		_ => state.ToString()
	};

	private static string Describe(EnemyEvent item) => item.Kind switch
	{
		EnemyEventKind.Found => "최초 발견",
		EnemyEventKind.Reacquired => "재발견",
		EnemyEventKind.Lost => "시야 상실 · " + TankSensorEditor.StateText(item.Sight),
		EnemyEventKind.Combat => $"{StateText(item.PreviousState)} → {StateText(item.CombatState)}",
		EnemyEventKind.Fired => $"실제 발사 #{item.ShotId}",
		EnemyEventKind.Chamber => "약실 · " + ChamberText(item.Chamber),
		EnemyEventKind.FireCheck => "사격 판정 · " + CheckText(item.Check),
		_ => "전차 제거"
	};

	private static string Status(in EnemySnapshot report)
	{
		if (report.Removed) return "등록 해제";
		if (report.IsVisible) return report.Sightings == 1 ? "관측 중" : "재발견 · 관측 중";
		if (report.Sight == TankSensor.SightState.Confirming)
			return report.HasSeen ? "재발견 확인 중" : "발견 확인 중";

		return report.HasSeen ? "시야 상실" : "미발견";
	}
}
