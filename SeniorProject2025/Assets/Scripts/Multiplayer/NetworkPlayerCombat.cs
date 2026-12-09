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
    /// <summary>The baton model in the officer's hand (the camo shop shows a copy of it).</summary>
    public GameObject BatonModel => batonInHand;

    [Header("Effects")]
    [SerializeField] private float muzzleFlashTime = 0.05f;
    [SerializeField] private float gunshotRange = 60f;

    // How long a teammate's hit still counts as "who took you down"
    private const float KillCreditSeconds = 5f;
    // Share of the victim's money the killer takes (random between these)
    private const float KillStealMin = 0.10f;
    private const float KillStealMax = 0.50f;

    private static readonly int WeaponHash = Animator.StringToHash("Weapon");
    private static readonly int ShootHash = Animator.StringToHash("Shoot");
    private static readonly int DeadHash = Animator.StringToHash("Dead");
    private const int UpperBodyLayer = 1;

    private NetworkPlayer player;
    private AudioSource audioSource;
    private Light muzzleLight;
    private float muzzleTimer;

    // Baton swing, posed by hand on top of the animation (the mocap set has no swing clip)
    [Header("Baton swing (degrees, around the shoulder)")]
    [SerializeField] private float swingDuration = 0.45f;
    [SerializeField] private float windUpAngle = 150f;  // arm raised forward and up, overhead
    [SerializeField] private float strikeAngle = 40f;   // arm ends down in front of the body
    [SerializeField] private float elbowCock = 70f;     // forearm bent back during the wind-up
    private float swingStart = -100f;
    private Transform upperArm, lowerArm;

    private bool wasDead;
    private bool batonPainted;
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
        if (!batonPainted && batonInHand != null && batonInHand.activeSelf)
        {
            batonPainted = PaintBaton();
            if (batonPainted)
                player.ResetBatonCamo(); // paint the camo over the fresh colours
        }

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

    /// <summary>A teammate raised or lowered their riot shield: play its sound where they are.</summary>
    public void PlayShieldSound(bool up)
    {
        FPShooting local = LocalPlayer.Shooting;
        AudioClip clip = local == null ? null : up ? local.shieldOpen : local.shieldClose;
        if (clip == null)
            return;
        audioSource.PlayOneShot(clip);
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
        if (player.IsBodyVisible)
            swingStart = Time.time;
    }

    // After the Animator: an overhand baton strike on the right arm.
    // Wind up (arm raised overhead, elbow bent back), strike down in front, then ease back.
    void LateUpdate()
    {
        float t = (Time.time - swingStart) / Mathf.Max(0.05f, swingDuration);
        if (t < 0f || t >= 1f || player.IsDead.Value)
            return;

        if (upperArm == null)
        {
            Animator anim = player.BodyAnimator;
            if (anim == null || !anim.isHuman)
                return;
            upperArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            lowerArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (upperArm == null)
                return;
        }

        float arm, elbow;
        if (t < 0.35f)
        {
            float k = Smooth(t / 0.35f);
            arm = Mathf.Lerp(0f, windUpAngle, k);
            elbow = Mathf.Lerp(0f, elbowCock, k);
        }
        else if (t < 0.6f)
        {
            float k = (t - 0.35f) / 0.25f;
            k *= k; // speeds up into the hit
            arm = Mathf.Lerp(windUpAngle, strikeAngle, k);
            elbow = Mathf.Lerp(elbowCock, 0f, k);
        }
        else
        {
            float k = Smooth((t - 0.6f) / 0.4f);
            arm = Mathf.Lerp(strikeAngle, 0f, k);
            elbow = 0f;
        }

        // Around the body's right axis: a negative angle swings a hanging arm forward and up
        Vector3 axis = transform.right;
        upperArm.rotation = Quaternion.AngleAxis(-arm, axis) * upperArm.rotation;
        if (lowerArm != null && elbow > 0f)
            lowerArm.rotation = Quaternion.AngleAxis(-elbow, axis) * lowerArm.rotation;
    }

    private static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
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
        foreach (NetworkPlayer np in NetworkPlayer.All)
            if (np != null && np.OwnerClientId == lastAttacker)
                Juice.DamageFrom(np.transform.position);
        health.TakeDamage(damage);
    }

    /// <summary>
    /// Puts a camo (by name, as the camo shop saves it) on the gun in this officer's hand.
    /// The materials come from your own gun's camo list. Returns false if it can't be done yet.
    /// </summary>
    public bool ApplyCamo(string camoName)
    {
        if (gunInHand == null)
            return false;
        GunCamos camos = FindFirstObjectByType<GunCamos>(FindObjectsInactive.Include);
        if (camos == null)
            return false; // not in the city yet
        // No camo bought (or an unknown one): the gun's normal colour, same as your own gun
        Material camo = string.IsNullOrEmpty(camoName) ? null : GunCamos.FindMaterialByName(camos.camoMaterials, camoName);
        if (camo == null)
        {
            camos.CaptureDefault(); // in case your gun hasn't been drawn yet
            camo = camos.DefaultMaterial;
        }
        if (camo == null)
            return false; // your gun hasn't started yet
        foreach (MeshRenderer r in gunInHand.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                mats[i] = camo;
            r.sharedMaterials = mats;
        }
        return true;
    }

    /// <summary>
    /// Puts this player's baton camo on the baton in their hand (none/"Default": its normal colours).
    /// Returns false if it can't be done yet.
    /// </summary>
    public bool ApplyBatonCamo(string camoName)
    {
        if (batonInHand == null || !batonPainted)
            return false; // painted with the normal colours first, the first time it's drawn
        Material camo = BatonCamos.Find(camoName);
        if (camo == null)
            return PaintBaton();
        foreach (MeshRenderer r in batonInHand.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                mats[i] = camo;
            r.sharedMaterials = mats;
        }
        return true;
    }

    /// <summary>
    /// The baton model comes in white, and the game colours it on your own first-person baton.
    /// Copy those materials (part by part) onto the baton in this officer's hand.
    /// </summary>
    private bool PaintBaton()
    {
        FPShooting local = LocalPlayer.Shooting;
        if (local == null || local.melee == null)
            return false; // your rig isn't loaded yet

        var parts = new System.Collections.Generic.Dictionary<Mesh, Material[]>();
        Material[] fallback = null;
        foreach (MeshRenderer r in local.melee.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter f = r.GetComponent<MeshFilter>();
            Material[] own = BatonCamos.Original(r); // your baton's colours without your camo
            if (f == null || f.sharedMesh == null || own.Length == 0)
                continue;
            if (!parts.ContainsKey(f.sharedMesh))
                parts[f.sharedMesh] = own;
            if (fallback == null)
                fallback = own;
        }
        if (fallback == null)
            return false;

        foreach (MeshRenderer r in batonInHand.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter f = r.GetComponent<MeshFilter>();
            if (f != null && f.sharedMesh != null && parts.TryGetValue(f.sharedMesh, out Material[] own))
            {
                r.sharedMaterials = own;
                continue;
            }
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                mats[i] = fallback[0];
            r.sharedMaterials = mats;
        }
        return true;
    }

    /// <summary>An enemy (run by the host) hit this player. Runs on this player's own machine.</summary>
    [Rpc(SendTo.Owner)]
    public void TakeEnemyDamageRpc(float damage, Vector3 from)
    {
        PlayerHealth health = LocalPlayer.Health;
        if (health == null)
            return;
        Juice.DamageFrom(from);
        health.TakeDamage(Mathf.Clamp(damage, 0f, 200f));
    }

    private void WatchOwnDeath(bool dead)
    {
        if (dead && !wasDead)
        {
            bool byTeammate = lastAttacker != ulong.MaxValue && Time.time - lastAttackTime <= KillCreditSeconds;
            PlayerData data = LocalPlayer.Data;

            int stolen = 0;
            int bounty = 0;
            bool hadBounty = byTeammate && Bounty.Holder == player;
            if (hadBounty)
            {
                // Bounty claimed: you lose your whole balance, and the killer gets it x1.2 to x2
                // (the game adds the extra)
                if (data != null)
                {
                    bounty = Bounty.Payout(player, data.credits);
                    if (data.credits > 0)
                        data.SpendCredits(data.credits);
                }
            }
            else if (byTeammate && data != null && data.credits > 0)
            {
                // Rogue cops: whoever took you down takes 10% to 50% of your money
                stolen = Mathf.FloorToInt(data.credits * Random.Range(KillStealMin, KillStealMax));
                if (stolen > 0)
                    data.SpendCredits(stolen);
            }

            DiedRpc(byTeammate ? lastAttacker : ulong.MaxValue, stolen, hadBounty, bounty);
            lastAttacker = ulong.MaxValue;
            player.ResetPvpKills(); // any death ends your kill streak (and your bounty)
        }
        wasDead = dead;
    }

    /// <summary>Kill feed: tells everyone (including the victim) who went down.</summary>
    [Rpc(SendTo.Everyone)]
    public void DiedRpc(ulong killerClientId, int stolen, bool hadBounty, int bounty)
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

                    if (hadBounty)
                    {
                        // Claiming a bounty pays out but doesn't count as a PvP kill
                        message = (p.IsOwner ? "You" : p.DisplayName) + " claimed the BOUNTY on "
                            + (IsOwner ? "you" : victim) + ": $" + bounty.ToString("N0");
                        if (p.IsOwner && LocalPlayer.Data != null && bounty > 0)
                            LocalPlayer.Data.AddCredits(bounty);
                        Bounty.ShowClaimed(message);
                        return;
                    }

                    if (p.IsOwner)
                        p.AddPvpKill(); // your kill streak (the highest streak has the bounty)

                    if (stolen > 0)
                    {
                        if (p.IsOwner)
                        {
                            message += " and took " + stolen + " credits";
                            if (LocalPlayer.Data != null)
                                LocalPlayer.Data.AddCredits(stolen);
                        }
                        else if (IsOwner)
                        {
                            message += " and took " + stolen + " of your credits";
                        }
                    }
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
