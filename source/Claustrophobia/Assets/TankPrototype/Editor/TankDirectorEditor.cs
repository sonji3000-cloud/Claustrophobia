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

		EditorGUILayout.LabelField("판 ID", director.RunId.ToString("N"));
		EditorGUILayout.LabelField("호스트 틱 / 경과 시간", $"{director.Tick} / {director.Elapsed:F3}초");
		EditorGUILayout.LabelField("등록 전차", $"{director.Count}대");

		for (int i = 0; i < director.SlotCount; i++)
		{
			EnemyReport report = director.GetReport(i);
			if (report == null) continue;

			string slot = report.IsStationary ? $"슬롯 {i} (고정)" : $"슬롯 {i}";
			using (new EditorGUI.DisabledScope(true))
				EditorGUILayout.ObjectField($"{slot}  {report.Id}", report.AI, typeof(TankAI), true);
		}
	}
}
