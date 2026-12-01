using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class LobbyInput : MonoBehaviour
{
	[SerializeField] private string gameScenePath;
	[SerializeField] private InputField roomName;
	[SerializeField] private LobbyRooms rooms;

	private bool entering;

	private void Update()
	{
		Keyboard keyboard = Keyboard.current;
		if (keyboard == null || !keyboard.f12Key.wasPressedThisFrame) return;

		EnterGame(null);
	}

	public void CreateRoom() => EnterGame(roomName != null ? roomName.text : null);

	internal void JoinRoom(string name, string region) => EnterGame(name, joinOnly: true, region: region);

	private async void EnterGame(string name, bool joinOnly = false, string region = null)
	{
		if (!isActiveAndEnabled || entering) return;
		int sceneIndex = SceneUtility.GetBuildIndexByScenePath(gameScenePath);
		if (sceneIndex < 0)
		{
			Debug.LogError($"The lobby's game scene is missing from Build Settings: {gameScenePath}", this);
			return;
		}

		entering = true;
		try
		{
			if (rooms != null) await rooms.StopLobby();
			if (this == null || !isActiveAndEnabled) return;
			if (SceneManager.LoadSceneAsync(sceneIndex, LoadSceneMode.Single) == null) return;

			SessionJoinInit.SetNextRoom(name, joinOnly, region);
			enabled = false;
		}
		finally
		{
			entering = false;
		}
	}
}
