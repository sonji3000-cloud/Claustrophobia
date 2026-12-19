using UnityEngine;

[DisallowMultipleComponent]
public sealed class StreetPropLifetime : MonoBehaviour
{
	[SerializeField] private CarentanDrive drive;
	[SerializeField] private Collider[] colliders;
	[SerializeField, Min(0f)] private float passAfter = 1f;
	[SerializeField, Min(0f)] private float removeAfter = 5f;

	private bool hit;
	private bool passThrough;

	internal bool StartTimer(TankMotor motor)
	{
		if (hit || !isActiveAndEnabled || drive == null) return false;

		drive.RegisterTank(motor.gameObject);
		return RestoreTimer(0f);
	}

	internal bool RestoreTimer(float elapsed)
	{
		if (hit) return true;
		hit = true;

		float remaining = Mathf.Max(passAfter, removeAfter) - elapsed;
		if (remaining <= 0f)
		{
			gameObject.SetActive(false);
			Destroy(gameObject);
			return false;
		}

		if (elapsed >= passAfter) OpenToTanks();
		else Invoke(nameof(OpenToTanks), passAfter - elapsed);
		Destroy(gameObject, remaining);
		return true;
	}

	private void OpenToTanks()
	{
		passThrough = true;
		drive.OpenProp(this);
	}

	internal void IgnoreTank(Collider tank)
	{
		if (tank == null || !tank.enabled || !tank.gameObject.activeInHierarchy) return;

		foreach (Collider collider in colliders)
			if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy)
				Physics.IgnoreCollision(collider, tank);
	}

	internal void RefreshTankContacts()
	{
		if (passThrough && drive != null) drive.OpenProp(this);
	}

	private void OnDestroy()
	{
		if (passThrough && drive != null) drive.ForgetProp(this);
	}
}
