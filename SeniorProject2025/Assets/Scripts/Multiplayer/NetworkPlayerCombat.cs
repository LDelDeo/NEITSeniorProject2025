using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The combat side of a player's body (Phase 2):
/// - shows the weapon they're holding (pistol or baton) in the officer's hand
/// - plays their shots and baton swings for everyone else: shooting animation, gunshot sound,
///   muzzle flash and bullet impact
/// - friendly fire: your hits on a teammate are sent to that teammate's machine, which applies
///   them to their own health (so their shield, death and respawn work exactly like single-player)
/// - death: the body plays the death animation, and everyone gets a "taken down" message
///
/// Shots are decided by the shooter (their own raycast), which feels instant for them and is fine
/// for co-op. Sits next to <see cref="NetworkPlayer"/> on the player prefab.
/// </summary>
[RequireComponent(typeof(NetworkPlayer))]
public class NetworkPlayerCombat : NetworkBehaviour
{
    [Header("Weapons in hand (built by the setup tool, under the right hand bone)")]
    [SerializeField] private GameObject gunInHand;
    [SerializeField] private GameObject batonInHand;

    [Header("Effects")]
    [SerializeField] private float muzzleFlashTime = 0.05f;
    [SerializeField] private float gunshotRange = 60f;

    // How long a teammate's hit still counts as "who took you down"
    private const float KillCreditSeconds = 5f;

    private static readonly int WeaponHash = Animator.StringToHash("Weapon");
    private static readonly int ShootHash = Animator.StringToHash("Shoot");
    private static readonly int MeleeHash = Animator.StringToHash("Melee");
    private static readonly int DeadHash = Animator.StringToHash("Dead");
    private const int UpperBodyLayer = 1;

    private NetworkPlayer player;
    private AudioSource audioSource;
    private Light muzzleLight;
    private float muzzleTimer;

    private bool wasDead;
    private ulong lastAttacker = ulong.MaxValue;
    private float lastAttackTime = -100f;

    void Awake()
    {
        player = GetComponent<NetworkPlayer>();

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 1f; // 3D: you hear where a teammate is shooting from
        audioSource.minDistance = 3f;
        audioSource.maxDistance = gunshotRange;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.playOnAwake = false;
    }

    void Update()
    {
        if (!IsSpawned)
            return;

        bool visible = player.IsBodyVisible;
        bool dead = player.IsDead.Value;
        var weapon = (FPShooting.WeaponType)player.Weapon.Value;

        SetActive(gunInHand, visible && !dead && weapon == FPShooting.WeaponType.Gun);
        SetActive(batonInHand, visible && !dead && weapon == FPShooting.WeaponType.Melee);

        Animator anim = player.BodyAnimator;
        if (anim != null && anim.isActiveAndEnabled && anim.runtimeAnimatorController != null)
        {
            anim.SetInteger(WeaponHash, player.Weapon.Value);
            anim.SetBool(DeadHash, dead);
            if (anim.layerCount > UpperBodyLayer)
                anim.SetLayerWeight(UpperBodyLayer, dead ? 0f : 1f);
        }

        if (muzzleLight != null && muzzleLight.enabled)
        {
            muzzleTimer -= Time.deltaTime;
            if (muzzleTimer <= 0f)
                muzzleLight.enabled = false;
        }

        if (IsOwner)
            WatchOwnDeath(dead);
    }

    private static void SetActive(GameObject go, bool active)
    {
        if (go != null && go.activeSelf != active)
            go.SetActive(active);
    }

    // ---------------------------------------------------------------- Shots and swings

    /// <summary>Sent by the shooter to everyone else.</summary>
    [Rpc(SendTo.NotMe)]
    public void ShotRpc(Vector3 end, bool hit, Vector3 normal)
    {
        Animator anim = player.BodyAnimator;
        if (anim != null && player.IsBodyVisible)
            anim.SetTrigger(ShootHash);

        FPShooting local = LocalPlayer.Shooting;

        // Gunshot sound from the shooter's position, using the same clip as your own gun
        if (local != null && local.gunShot != null)
        {
            audioSource.volume = PlayerPrefs.GetFloat("SFXVolume", 1f);
            audioSource.PlayOneShot(local.gunShot);
        }

        FlashMuzzle();

        // Same impact effects as your own shots
        if (hit && local != null)
            SpawnImpact(local, end, normal);
    }

    /// <summary>Sent by the swinger to everyone else.</summary>
    [Rpc(SendTo.NotMe)]
    public void MeleeRpc()
    {
        Animator anim = player.BodyAnimator;
        if (anim != null && player.IsBodyVisible)
            anim.SetTrigger(MeleeHash);
    }

    private void FlashMuzzle()
    {
        if (gunInHand == null || !gunInHand.activeInHierarchy)
            return;

        if (muzzleLight == null)
        {
            var go = new GameObject("MuzzleFlash");
            go.transform.SetParent(gunInHand.transform, false);
            muzzleLight = go.AddComponent<Light>();
            muzzleLight.type = LightType.Point;
            muzzleLight.color = new Color(1f, 0.8f, 0.45f);
            muzzleLight.range = 4f;
            muzzleLight.intensity = 3f;
            muzzleLight.shadows = LightShadows.None;
        }

        muzzleLight.enabled = true;
        muzzleTimer = muzzleFlashTime;
    }

    private static void SpawnImpact(FPShooting local, Vector3 point, Vector3 normal)
    {
        if (normal == Vector3.zero)
            normal = Vector3.up;

        if (local.HitEffect != null)
        {
            GameObject impact = Instantiate(local.HitEffect, point + normal * 0.4f, Quaternion.LookRotation(normal));
            Destroy(impact, 2f);
        }

        if (local.BulletHoleEffect != null)
        {
            Vector3 forward = Vector3.ProjectOnPlane(Vector3.forward, normal);
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.ProjectOnPlane(Vector3.right, normal);
            Quaternion rotation = Quaternion.LookRotation(forward.normalized, normal) * Quaternion.Euler(0f, 180f, 180f);
            GameObject hole = Instantiate(local.BulletHoleEffect, point + normal * 0.01f, rotation);
            Destroy(hole, 2f);
        }
    }

    // ---------------------------------------------------------------- Friendly fire

    /// <summary>A teammate hit this player. Runs on this player's own machine.</summary>
    [Rpc(SendTo.Owner)]
    public void HitRpc(float damage, RpcParams rpcParams = default)
    {
        PlayerHealth health = LocalPlayer.Health;
        if (health == null)
            return;

        // Keep it sane even if a modified client sends something silly
        damage = Mathf.Clamp(damage, 0f, NetworkPlayer.FriendlyGunDamage * 4f);

        lastAttacker = rpcParams.Receive.SenderClientId;
        lastAttackTime = Time.time;
        health.TakeDamage(damage);
    }

    private void WatchOwnDeath(bool dead)
    {
        if (dead && !wasDead)
        {
            bool byTeammate = lastAttacker != ulong.MaxValue && Time.time - lastAttackTime <= KillCreditSeconds;
            DiedRpc(byTeammate ? lastAttacker : ulong.MaxValue);
            lastAttacker = ulong.MaxValue;
        }
        wasDead = dead;
    }

    /// <summary>Kill feed: tells everyone (including the victim) who went down.</summary>
    [Rpc(SendTo.Everyone)]
    public void DiedRpc(ulong killerClientId)
    {
        string victim = player.DisplayName;
        string message = victim + " went down";

        if (killerClientId != ulong.MaxValue)
        {
            foreach (NetworkPlayer p in NetworkPlayer.All)
            {
                if (p.OwnerClientId == killerClientId)
                {
                    message = p.IsOwner ? "You took down " + victim
                        : IsOwner ? p.DisplayName + " took you down"
                        : p.DisplayName + " took down " + victim;
                    break;
                }
            }
        }
        else if (IsOwner)
        {
            message = "You went down";
        }

        MultiplayerToast.Show(message);
    }
}
