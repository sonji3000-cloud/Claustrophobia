using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class LobbyInput : MonoBehaviour
{
	[SerializeField] private string gameScenePath;
	[SerializeField] private InputField roomName;

	private void Update()
	{
		Keyboard keyboard = Keyboard.current;
		if (keyboard == null || !keyboard.f12Key.wasPressedThisFrame) return;

		EnterGame(null);
	}

	public void CreateRoom() => EnterGame(roomName != null ? roomName.text : null);

	private void EnterGame(string name)
	{
		if (!isActiveAndEnabled) return;
		int sceneIndex = SceneUtility.GetBuildIndexByScenePath(gameScenePath);
		if (sceneIndex < 0)
		{
			Debug.LogError($"The lobby's game scene is missing from Build Settings: {gameScenePath}", this);
			return;
		}

		if (SceneManager.LoadSceneAsync(sceneIndex, LoadSceneMode.Single) == null) return;
		SessionJoinInit.SetNextRoomName(name);
		enabled = false;
	}
}
