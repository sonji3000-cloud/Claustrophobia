using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(TankDirector))]
public sealed class TankDirectorEditor : Editor
{
	public override bool RequiresConstantRepaint() => EditorApplication.isPlaying;

	public override void OnInspectorGUI()
	{
		var director = (TankDirector)target;
		if (!director.IsActive)
		{
			EditorGUILayout.HelpBox("호스트에서 전투를 시작하면 등록된 전차가 표시됩니다. 배치 시험은 0키로 시작합니다.", MessageType.Info);
			return;
		}

		int visible = 0;
		for (int i = 0; i < director.SlotCount; i++)
			if (director.GetReport(i)?.IsVisible == true) visible++;

		double now = director.Elapsed;
		EditorGUILayout.LabelField("플레이어 관측", $"현재 {visible}대 / 등록 {director.Count}대", EditorStyles.boldLabel);
		EditorGUILayout.LabelField("호스트 틱 / 경과 시간", $"{director.Tick} / {now:F3}초");
		using (new EditorGUI.DisabledScope(true))
			EditorGUILayout.ObjectField("관측 대상", director.Player, typeof(TankHealth), true);

		for (int i = 0; i < director.SlotCount; i++)
		{
			EnemyReport report = director.GetReport(i);
			if (report != null) DrawReport(report, director.Player, now);
		}

		EditorGUILayout.LabelField("판 ID", director.RunId.ToString("N"), EditorStyles.miniLabel);
	}

	private static void DrawReport(EnemyReport report, TankHealth player, double now)
	{
		using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
		{
			Rect heading = EditorGUILayout.GetControlRect();
			Color color = report.IsVisible ? new Color(.25f, .8f, .52f)
				: report.HasSeen ? new Color(1f, .65f, .18f) : Color.gray;
			EditorGUI.DrawRect(new Rect(heading.x, heading.y + 2, 4, heading.height - 4), color);
			heading.xMin += 9;
			EditorGUI.LabelField(heading, $"{report.AI.name}   {Status(report)}", EditorStyles.boldLabel);

			string slot = report.IsStationary ? $"슬롯 {report.Slot} (고정)" : $"슬롯 {report.Slot}";
			using (new EditorGUI.DisabledScope(true))
				EditorGUILayout.ObjectField($"{slot}  {report.Id}", report.AI, typeof(TankAI), true);

			string state = report.LastScanAt < 0d ? "검사 대기"
				: $"{TankSensorEditor.StateText(report.Sight)}  ({report.LastScanAt:F3}초)";
			EditorGUILayout.LabelField("최근 센서 판정", state);
			if (report.Blocker != null)
				EditorGUILayout.LabelField(report.IsVisible ? "부분 가림" : "가림 물체", report.Blocker.name);

			if (!report.HasSeen) return;

			EditorGUILayout.LabelField("마지막 목격 위치", report.LastSeenPosition.ToString("F2"));
			EditorGUILayout.LabelField("마지막 목격 시각", $"{report.LastSeenAt:F3}초  ({now - report.LastSeenAt:F1}초 전)");
			if (!report.IsVisible)
			{
				TankSensor sensor = report.Sensor;
				bool remembered = sensor.HasMemory && sensor.SelectedTarget.Health == player;
				EditorGUILayout.LabelField("개별 전차의 기억", remembered ? "유지 중" : "없음 · 지휘관 기록 유지");
			}

			EditorGUILayout.LabelField("최초 발견", $"{report.FirstSeenAt:F3}초");
			if (report.Sightings > 1)
				EditorGUILayout.LabelField($"최근 재발견 (총 {report.Sightings - 1}회)", $"{report.AcquiredAt:F3}초");
			if (report.Losses == 0) return;

			string reason = TankSensorEditor.StateText(report.LossReason);
			EditorGUILayout.LabelField($"최근 상실 (총 {report.Losses}회)", $"{report.LostAt:F3}초  {reason}");
			if (report.LossBlocker != null && report.LossBlocker != report.Blocker)
				EditorGUILayout.LabelField("상실 당시 가림 물체", report.LossBlocker.name);
		}
	}

	private static string Status(EnemyReport report)
	{
		if (report.IsVisible) return report.Sightings == 1 ? "관측 중" : "재발견 · 관측 중";
		if (report.Sight == TankSensor.SightState.Confirming)
			return report.HasSeen ? "재발견 확인 중" : "발견 확인 중";

		return report.HasSeen ? "시야 상실" : "미발견";
	}
}
