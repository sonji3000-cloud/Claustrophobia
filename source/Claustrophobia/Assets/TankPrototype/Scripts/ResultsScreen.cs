using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class ResultsScreen : MonoBehaviour
{
	public const string ScenePath = "Assets/TankPrototype/Scenes/Results.unity";

	[SerializeField] private Text title;
	[SerializeField] private Text message;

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
			: reason != null ? "호스트와의 연결이 종료되었습니다.\n" + reason : "세션이 종료되었습니다.";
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
