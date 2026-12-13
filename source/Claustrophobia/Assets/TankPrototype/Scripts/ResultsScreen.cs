using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class ResultsScreen : MonoBehaviour
{
	public const string ScenePath = "Assets/TankPrototype/Scenes/Results.unity";

	[SerializeField] private Text title;
	[SerializeField] private Text message;
	[SerializeField] private Text playTime;
	[SerializeField] private Text destroyedTanks;
	[SerializeField] private Text missionNames;
	[SerializeField] private Text missionResults;

	private static bool succeeded;
	private static string reason;
	private Font font;
	private bool returning;

	internal static void Prepare(bool success, string error)
	{
		succeeded = success;
		reason = error;
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetResult() => Prepare(false, null);

	private void Awake()
	{
		Cursor.lockState = CursorLockMode.None;
		Cursor.visible = true;

		font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans KR", "Arial" }, 48);
		if (font != null)
			foreach (Text label in GetComponentsInChildren<Text>(true)) label.font = font;

		title.text = succeeded ? "임무 성공" : reason != null ? "호스트 연결 종료" : "결산";
		message.text = succeeded ? "마지막 임무를 완료했습니다."
			: reason != null ? $"마지막으로 동기화된 기록입니다. ({reason})" : "세션이 종료되었습니다.";
		ShowRecord(GameRecord.Current);
	}

	private void ShowRecord(GameRecord record)
	{
		int seconds = record.PlaySeconds;
		playTime.text = $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
		destroyedTanks.text = $"{record.DestroyedTanks}대";

		missionNames.text = record.Missions.Count == 0 ? "등록된 임무가 없습니다." : string.Join("\n", record.Missions);
		var results = new StringBuilder();
		for (int i = 0; i < record.Missions.Count; i++)
		{
			if (i > 0) results.Append('\n');
			results.Append(record.IsCompleted(i) ? "<color=#B7D9AE>성공</color>" : "미완료");
		}
		missionResults.text = results.ToString();
	}

	public void ReturnLobby()
	{
		if (returning) return;
		returning = true;
		SceneManager.LoadSceneAsync("Assets/TankPrototype/Scenes/Lobby.unity", LoadSceneMode.Single);
	}

	private void OnDestroy()
	{
		if (font != null) Destroy(font);
	}
}
