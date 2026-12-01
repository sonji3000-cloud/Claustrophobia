using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
public sealed class CommanderSightTargeting : MonoBehaviour
{
	[SerializeField] private Image aim;
	[SerializeField] private Image ring;
	[SerializeField] private MonitorPing pingHud;
	[SerializeField] private LayerMask sightMask = Physics.DefaultRaycastLayers;
	[SerializeField, Min(.05f)] private float holdSeconds = .4f;
	[SerializeField, Min(0f)] private float confirmSeconds = .5f;
	[SerializeField] private Color holdTint = new(1f, .83f, .47f);
	[SerializeField] private Color confirmTint = new(.61f, .9f, .78f);

	private RectTransform aimRect;
	private RectTransform canvasRect;
	private TankTarget target;
	private uint version;
	private float startedAt;
	private float confirmUntil;

	private void Awake()
	{
		aimRect = aim != null ? aim.rectTransform : null;
		canvasRect = (RectTransform)transform;
	}

	internal void Show(Camera camera, CommanderMapView map, TankTestMode mode, TankCrew crew)
	{
		if (pingHud != null) pingHud.BindSight(camera, map, mode, crew);
		gameObject.SetActive(true);
	}

	internal void Read(Camera camera, Vector2 point, bool pressed, bool held, CommanderMapView map)
	{
		if (aim == null || ring == null || canvasRect == null) return;

		Vector2 local = default;
		bool inView = camera.pixelRect.Contains(point) &&
			RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, point, null, out local);
		aim.enabled = inView;
		if (!inView)
		{
			ResetHold();
			return;
		}

		aimRect.anchoredPosition = local - canvasRect.rect.center;
		float now = Time.unscaledTime;
		if (pressed)
		{
			confirmUntil = 0f;
			ring.fillAmount = 0f;
			target = held ? FindEnemy(camera, point) : null;
			if (target == null) return;

			version = target.Version;
			startedAt = now;
			ring.color = holdTint;
			return;
		}

		if (target == null)
		{
			if (now >= confirmUntil) ring.fillAmount = 0f;
			return;
		}

		if (!held || target.Version != version || FindEnemy(camera, point) != target)
		{
			ResetHold();
			return;
		}

		ring.fillAmount = Mathf.Clamp01((now - startedAt) / holdSeconds);
		if (ring.fillAmount < 1f) return;

		if (map != null && map.IsBound && !map.TrySetTargetPing(target))
		{
			ResetHold();
			return;
		}

		ring.color = confirmTint;
		confirmUntil = now + confirmSeconds;
#if UNITY_EDITOR
		Debug.Log($"[Commander sight] Confirmed {target.name}.", target);
#endif
		target = null;
	}

	private TankTarget FindEnemy(Camera camera, Vector2 point)
	{
		Ray ray = camera.ScreenPointToRay(point);
		PhysicsScene world = camera.gameObject.scene.GetPhysicsScene();
		float range = camera.farClipPlane - camera.nearClipPlane;
		if (!world.Raycast(ray.origin, ray.direction, out RaycastHit hit, range, sightMask & camera.cullingMask,
			QueryTriggerInteraction.Ignore)) return null;

		return TankTarget.TryResolve(hit.collider, out TankTarget enemy) && enemy.IsEnemy && enemy.CanTarget
			? enemy : null;
	}

	private void OnDisable()
	{
		ResetHold();
		if (pingHud != null) pingHud.SetFeed(null);
	}

	private void ResetHold()
	{
		target = null;
		confirmUntil = 0f;
		if (ring != null) ring.fillAmount = 0f;
	}
}
