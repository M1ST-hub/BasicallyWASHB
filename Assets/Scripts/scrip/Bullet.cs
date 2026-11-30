using Unity.Netcode;
using UnityEngine;

public class Bullet : MonoBehaviour
{
    public Transform bulletExit;
    public GameObject bulletPref;

    public float range = 100f;
    public int damage = 10;

    public Camera cam;

    public void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            ShootBullet();
        }
    }

    [Rpc(SendTo.Everyone)]
    public void ShootBullet()
    {
        RaycastHit hit;
        if (Physics.Raycast(cam.transform.position, cam.transform.forward, out hit, range))
        {
            // Look on the hit object and its parents, in case the collider is on a child of the player.
            Target target = hit.collider.GetComponentInParent<Target>();

            Debug.Log($"[Damage] Shot hit {hit.collider.name}" + (target != null ? $" (player {target.name})" : " (not a player)"));

            if (target != null)
            {
                target.TakeDamageRpc(damage);
            }
        }
        
        GameObject laser = Instantiate(bulletPref, bulletExit.position, bulletExit.rotation);
        Destroy(laser, 2f);
    }
}
