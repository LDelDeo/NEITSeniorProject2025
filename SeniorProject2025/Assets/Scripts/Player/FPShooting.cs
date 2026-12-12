using System.Collections.Generic;
using UnityEngine;
using System.Collections;
using UnityEngine.UI;
using TMPro;

public class FPShooting : MonoBehaviour
{
    [Header("Grabs")]
    public PlayerStats playerStats;
    public FPController fpController;
    private PlayerHealth playerHealth;
    public Camera cam;
    public Animator shieldAnim;
    public Animator gunAnim;
    public Animator meleeAnim;
    public GameObject gun;
    public GameObject melee;
    private EnterDrugDeal enterDrugDeal;
    private EnterGraffiti enterGraffiti;
    public Animator weaponTypeAnim;
    public Button imStuckBtn;

    [Header("Shooting & Reloading")]
    public TMP_Text bulletsText;
    public TMP_Text reloadText;
    public ParticleSystem muzzleFlash;
    private bool isReloading = false;
    public Image reticle;
    private Crosshair crosshair; // drawn in the reticle's place (see Crosshair)
    public AudioSource gunAudio;
    public AudioClip gunShot;
    public AudioClip reloadSound;

    [Header("Camera Shake Settings")]
    public float shakeMagnitude = 0.1f;
    public float shakeDuration = 0.2f;

    [Header("Shield Settings")]
    private Coroutine shieldCoroutine;
    private Coroutine shieldCooldownRoutine;
    public TMP_Text shieldStatusText;
    public Image shieldCooldownBar;
    public AudioSource shieldAudio;
    public AudioClip shieldOpen;
    public AudioClip shieldClose;

    [Header("Hitmarker Settings")]
    public Image hitmarkerImage;
    public Image DeathMarkerImage;
    public float hitmarkerDuration = 0.1f;
    public float DeathmarkerDuration = 0.1f;
    private Coroutine hitmarkerRoutine;
    private Coroutine deathmarkerRoutine;

    [Header("VFX Hit")]
    [SerializeField] private GameObject hitEffectPrimary;   // Impact
    [SerializeField] private GameObject hitEffectSecondary; // Bullet Hole

    // Online co-op shows teammates' shots with the same effects
    public GameObject HitEffect => hitEffectPrimary;
    public GameObject BulletHoleEffect => hitEffectSecondary;

    // Weapon Types
    public enum WeaponType { Gun, Melee, None }
    public WeaponType currentWeapon = WeaponType.Gun;
    private WeaponType lastHeldWeapon = WeaponType.Gun;
    // The safe zones you're in. A set (not a counter) so a zone that's re-entered twice, switched
    // off, or left by a teleport (spawning, respawning, leaving the station) can't leave you unarmed
    private readonly System.Collections.Generic.HashSet<Collider> noWeaponZones = new System.Collections.Generic.HashSet<Collider>();
    private bool inNoWeaponZone;
    public bool isInNoWeaponZone => inNoWeaponZone;
    public TMP_Text noWeaponAlert;

    // Layers 14 (Player) and 16 (Cop Car) are ignored by every weapon raycast.
    private const int PlayerLayer = 14;
    private const int CopCarLayer = 16;
    private static readonly int WeaponRaycastMask = ~((1 << PlayerLayer) | (1 << CopCarLayer));

    private static readonly Vector3 ScreenCenter = new Vector3(0.5f, 0.5f, 0f);

    private const int BaseMagazineSize = 16;
    private const int BulletsPerAmmoLevel = 2;
    private const int LowAmmoWarning = 3;


    private bool HasAmmo => playerStats.bullets > 0;

    void Awake()
    {
        LocalPlayer.Register(this);
    }

    // The pistol sat far out at the right edge of the screen. Its own animations (sprint, recoil)
    // key its position, so it moves through a new parent, shifted in and up, instead.
    private static readonly Vector3 GunViewOffset = new Vector3(-0.16f, 0.05f, 0f);

    private void PullGunIntoView()
    {
        Transform g = gunAnim != null ? gunAnim.transform : null;
        if (g == null || g.parent == null || g.parent.name == "GunViewOffset")
            return;
        var holder = new GameObject("GunViewOffset").transform;
        holder.SetParent(g.parent, false);
        holder.localPosition = GunViewOffset;
        holder.SetSiblingIndex(g.GetSiblingIndex());
        g.SetParent(holder, false);
    }

    private void Start()
    {
        if (reticle != null)
            crosshair = Crosshair.Create(reticle);
        PullGunIntoView();
        SwitchWeapon(WeaponType.Melee);
        BatonCamos.Apply(melee, BatonCamos.Selected); // same camo as the pistol (camo shop)
        // shield colour: picked up in Update (weapon painter SHIELDS tab)

        playerStats.bullets = GameSave.GetInt("Bullets", GetMaxBullets());
        playerStats.playerRangedDamage = LoadRangedDamage();
        playerStats.playerMeleeDamage = LoadMeleeDamage();

        reloadText.text = "";
        hitmarkerImage.enabled = false;

        shieldStatusText.text = "Shield Ready";
        shieldCooldownBar.fillAmount = 0f;

        fpController = LocalPlayer.Controller;
        playerHealth = LocalPlayer.Health;

        UpdateSFXVolumeFromPrefs();
    }

    // Last values shown on the HUD, so the text (and a new string) is only made when something changes
    private int shownBullets = int.MinValue;
    private WeaponType shownWeapon;
    private int shownShieldCooldownTenths = -1;
    private int appliedShieldColor = -1;
    private float shieldColorCheck;

    private void Update()
    {
        // The weapon painter opens on top of the city (Start doesn't run again): pick up a new shield colour
        if ((shieldColorCheck -= Time.unscaledDeltaTime) <= 0f)
        {
            shieldColorCheck = 0.5f;
            int shield = ShieldColors.Selected;
            if (shield != appliedShieldColor && shieldAnim != null)
            {
                appliedShieldColor = shield;
                ShieldColors.Apply(shieldAnim.gameObject, shield);
            }
        }
        if (playerStats.bullets != shownBullets || currentWeapon != shownWeapon)
        {
            shownBullets = playerStats.bullets;
            shownWeapon = currentWeapon;
            bulletsText.text = currentWeapon == WeaponType.Gun ? playerStats.bullets.ToString() : "";
        }

        PruneNoWeaponZones();
        if (ChatBox.IsTyping)
            return; // typing in the co-op chat: keys aren't for the gun
        HandleWeaponSwitchInput();
        UpdateReticle();

        // Left Click to Attack
        if (GameInput.Down(GameAction.Fire))
        {
            Shoot();
            MeleeAttack();
        }

        // Right Click to Shield
        if (GameInput.Down(GameAction.Aim))
            Block();

        if (GameInput.Up(GameAction.Aim))
            Unblock();

        // R to Reload
        if (GameInput.Down(GameAction.Reload))
            Reload();

        reloadText.text = (playerStats.bullets <= LowAmmoWarning && currentWeapon == WeaponType.Gun) ? "[" + GameInput.Label(GameAction.Reload) + "] to Reload" : "";
    }

    private void HandleWeaponSwitchInput()
    {
        imStuckBtn.interactable = !isInNoWeaponZone;

        if (isInNoWeaponZone)
            return;

        if (GameInput.Down(GameAction.Gun)) SwitchWeapon(WeaponType.Gun);
        if (GameInput.Down(GameAction.Baton)) SwitchWeapon(WeaponType.Melee);

        if (Input.GetAxis("Mouse ScrollWheel") != 0f || GameInput.WeaponCycle != 0)
            SwitchWeapon(currentWeapon == WeaponType.Gun ? WeaponType.Melee : WeaponType.Gun);
    }

    // Called by the options menu when the Audio slider changes. The gun and shield play at full;
    // the slider scales every sound through the listener (see GameAudio)
    public void UpdateSFXVolumeFromPrefs()
    {
        if (gunAudio != null)
            gunAudio.volume = 1f;

        if (shieldAudio != null)
            shieldAudio.volume = 1f;
    }

    private Ray CenterRay => cam.ViewportPointToRay(ScreenCenter);

    private void UpdateReticle()
    {
        float range = currentWeapon == WeaponType.Gun ? playerStats.playerRangedRange : playerStats.playerMeleeRange;

        bool onTarget = false;
        if (currentWeapon != WeaponType.None &&
            (currentWeapon == WeaponType.Gun ? GunRaycast(CenterRay, range, out RaycastHit hit) : MeleeRaycast(CenterRay, range, out hit)))
        {
            onTarget = NetworkPlayer.IsTeammate(hit.collider) ||
                       (currentWeapon == WeaponType.Gun
                           ? IsGunTarget(hit.collider)
                           : IsBatonTarget(hit.collider));
        }

        if (crosshair != null)
            crosshair.Tick(currentWeapon, onTarget, isReloading, fpController.isSprinting, playerStats.isBlocking,
                currentWeapon == WeaponType.Gun && playerStats.bullets <= LowAmmoWarning, isInNoWeaponZone);
    }

    private static bool IsBatonTarget(Collider col)
    {
        // The baton can't hurt orcs
        return col.CompareTag("GoblinGraffitiEnemy") ||
               col.CompareTag("MeleeHumanEnemy") ||
               col.CompareTag("RangedHumanEnemy") ||
               col.CompareTag("Npc") ||
               col.CompareTag("Vick");
    }

    private static bool IsGunTarget(Collider col)
    {
        return IsBatonTarget(col) ||
               col.CompareTag("MeleeOrcEnemy") ||
               col.CompareTag("RangedOrcEnemy");
    }

    private bool CanUseGun => currentWeapon == WeaponType.Gun && !playerStats.isBlocking && !fpController.isSprinting;

    private void Shoot()
    {
        if (!CanUseGun || isReloading)
            return;

        if (!HasAmmo)
        {
            Reload();
            return;
        }

        playerStats.bullets--;
        if (crosshair != null) crosshair.Kick();
        ShiftStats.ShotsFired++;
        muzzleFlash.Play();
        StartCoroutine(ShakeCamera());
        gunAnim.SetTrigger("ShootTrigger");
        gunAudio.PlayOneShot(gunShot);
        Juice.GunTail(gunAudio); // deeper tail under the shot

        Ray shot = CenterRay;
        bool hitSomething = GunRaycast(shot, playerStats.playerRangedRange, out RaycastHit hit);

        // Online: everyone else sees and hears the shot
        NetworkPlayer.ReportLocalShot(hitSomething, hit.point, hit.normal,
            cam.transform.position + cam.transform.forward * playerStats.playerRangedRange);

        if (!hitSomething)
            return;

        Collider col = hit.collider;

        // Headshots do double damage and flash a yellow hit marker
        markerHeadshot = IsHeadshot(hit, shot, playerStats.playerRangedRange, GunSlack);
        float damage = playerStats.playerRangedDamage * (markerHeadshot ? HeadshotGunMultiplier : 1f);
        try { ShootTarget(hit, col, damage); }
        finally { markerHeadshot = false; }
    }

    private void ShootTarget(RaycastHit hit, Collider col, float damage)
    {
        // Friendly fire
        if (NetworkPlayer.TryHitTeammate(col, NetworkPlayer.FriendlyGunDamage * damage))
        {
            Hitmarker();
            return;
        }

        // Online: shared enemies are run by the host, so the hit is sent there
        if (EnemySync.TryForwardHit(col, false, damage))
        {
            Hitmarker();
            SpawnHitEffects(hit);
            return;
        }

        if (!ApplyGunHit(col.gameObject, damage))
            HitCivilianOrVick(col);

        SpawnHitEffects(hit);
    }

    private void MeleeAttack()
    {
        if (playerStats.isBlocking || currentWeapon != WeaponType.Melee)
            return;

        meleeAnim.SetTrigger("Melee");
        if (crosshair != null) crosshair.Swing();
        NetworkPlayer.ReportLocalMelee();

        if (!MeleeRaycast(CenterRay, playerStats.playerMeleeRange, out RaycastHit hit))
        {
            Juice.BatonMiss();
            return;
        }

        // Baton can't damage orcs, but can damage humans, elves & other species
        Collider col = hit.collider;
        markerHeadshot = IsHeadshot(hit, CenterRay, playerStats.playerMeleeRange, MeleeSlack);
        float damage = playerStats.playerMeleeDamage * (markerHeadshot ? HeadshotBatonMultiplier : 1f) * Races.BatonDamageMultiplier;
        try { BatonTarget(col, damage); }
        finally { markerHeadshot = false; }
    }

    private void BatonTarget(Collider col, float damage)
    {
        // Friendly fire
        if (NetworkPlayer.TryHitTeammate(col, NetworkPlayer.FriendlyBatonDamage * damage))
        {
            Hitmarker();
            return;
        }

        if (EnemySync.TryForwardHit(col, true, damage))
        {
            Hitmarker();
            return;
        }

        if (!ApplyBatonHit(col.gameObject, damage))
            HitCivilianOrVick(col);
    }

    /// <summary>
    /// A gun hit on an enemy. Also used by the host for hits a teammate sent it (online the host
    /// runs the shared enemies). Returns false if the target isn't an enemy.
    /// </summary>
    public bool ApplyGunHit(GameObject target, float damage)
    {
        EnemySync.NoteLocalHit(target); // online: counts as helping with this crime
        if (target.CompareTag("GoblinGraffitiEnemy"))
        {
            target.GetComponent<GoblinGraffitiEnemy>().TakeDamageFromGun();
            MarkGraffitiFailed(); // You're not supposed to kill lower tier threats
        }
        else if (target.CompareTag("MeleeOrcEnemy"))
        {
            target.GetComponent<MeleeOrcEnemy>().TakeDamage(damage);
        }
        else if (target.CompareTag("RangedOrcEnemy"))
        {
            target.GetComponent<RangedOrcEnemy>().TakeDamage(damage);
        }
        else if (target.CompareTag("MeleeHumanEnemy"))
        {
            MeleeHumanEnemy enemy = target.GetComponent<MeleeHumanEnemy>();
            enemy.TakeDamageFromGun();
            enemy.ReportImproperKill(); // Assault and Vandalism both use this enemy, so it knows which crime it belongs to
        }
        else if (target.CompareTag("RangedHumanEnemy"))
        {
            target.GetComponent<RangedHumanEnemy>().TakeDamageFromGun();
            MarkDrugDealFailed();
        }
        else
        {
            return false;
        }
        return true;
    }

    /// <summary>A baton hit on an enemy (baton can't hurt orcs). Returns false if it isn't one.</summary>
    public bool ApplyBatonHit(GameObject target, float damage)
    {
        EnemySync.NoteLocalHit(target); // online: counts as helping with this crime
        if (target.CompareTag("GoblinGraffitiEnemy"))
        {
            target.GetComponent<GoblinGraffitiEnemy>().TakeDamageFromBaton(damage);
            MarkGraffitiFailed(); // Tier 1 threats should be handcuffed, not hit
        }
        else if (target.CompareTag("MeleeHumanEnemy"))
        {
            target.GetComponent<MeleeHumanEnemy>().TakeDamageFromBaton(damage);
        }
        else if (target.CompareTag("RangedHumanEnemy"))
        {
            target.GetComponent<RangedHumanEnemy>().TakeDamageFromBaton(damage);
        }
        else
        {
            return false;
        }
        return true;
    }

    private void HitCivilianOrVick(Collider col)
    {
        if (col.CompareTag("Npc"))
        {
            hittingCivilian = true;
            Deathmarker();
            hittingCivilian = false;
            col.GetComponent<NPCRagdoll>().Die();
        }
        else if (col.CompareTag("Vick"))
        {
            playerHealth.TakeDamage(1000);
            SteamAchievementsManager.Unlock("vick");
        }
    }

    private void MarkGraffitiFailed()
    {
        if (enterGraffiti == null)
            enterGraffiti = FindFirstObjectByType<EnterGraffiti>();
        if (enterGraffiti != null)
            enterGraffiti.crimeFoughtCorrectly = false;
    }

    private void MarkDrugDealFailed()
    {
        if (enterDrugDeal == null)
            enterDrugDeal = FindFirstObjectByType<EnterDrugDeal>();
        if (enterDrugDeal != null)
            enterDrugDeal.crimeFoughtCorrectly = false;
    }

    private void SpawnHitEffects(RaycastHit hit)
    {
        if (hitEffectPrimary != null)
        {
            Vector3 offsetPoint = hit.point + hit.normal * 0.4f;
            GameObject impact = Instantiate(hitEffectPrimary, offsetPoint, Quaternion.LookRotation(hit.normal));
            Destroy(impact, 2f);
        }

        if (hitEffectSecondary != null)
        {
            Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, hit.normal).normalized;
            Quaternion rotation = Quaternion.LookRotation(forward, hit.normal) * Quaternion.Euler(0f, 180f, 180f);

            Vector3 spawnPos = hit.point + hit.normal * 0.01f;
            GameObject bulletHole = Instantiate(hitEffectSecondary, spawnPos, rotation);
            Destroy(bulletHole, 2f);
        }
    }

    public void CancelReload()
    {
        if (isReloading)
        {
            isReloading = false;
            gunAnim.ResetTrigger("ReloadTrigger");
            gunAudio.Stop();
        }
        EndReloadSpeed();
    }

    // Sergeant perk: the reload animation and sound play faster
    private void EndReloadSpeed()
    {
        if (gunAnim != null)
            gunAnim.speed = 1f;
        if (gunAudio != null)
            gunAudio.pitch = 1f;
    }

    // Called by the reload animation event (see FPReload)
    public void RefillAmmo()
    {
        EndReloadSpeed();
        int maxBullets = GetMaxBullets();

        if (playerStats.bullets < maxBullets)
        {
            playerStats.bullets = maxBullets;
            isReloading = false;
            SaveBullets();
        }
    }

    public void SaveBullets()
    {
        GameSave.SetInt("Bullets", playerStats.bullets);
        GameSave.Save();
    }

    /// <summary>Online, after the upgrade store closes on top of the city: pick up the new levels.</summary>
    public void ReloadUpgrades()
    {
        playerStats.playerRangedDamage = LoadRangedDamage();
        playerStats.playerMeleeDamage = LoadMeleeDamage();
        playerStats.bullets = Mathf.Min(playerStats.bullets, GetMaxBullets());
    }

    public int GetMaxBullets()
    {
        int ammoLevel = UpgradeLevels.AmmoLevel; // from UpgradeManager (capped)
        return BaseMagazineSize + ammoLevel * BulletsPerAmmoLevel;
    }

    private float LoadRangedDamage()
    {
        return UpgradeLevels.GunDamage(UpgradeLevels.GunLevel);
    }

    private float LoadMeleeDamage()
    {
        return UpgradeLevels.BatonDamage(UpgradeLevels.BatonLevel);
    }

    private void Reload()
    {
        if (currentWeapon != WeaponType.Gun || isReloading || playerStats.bullets >= GetMaxBullets())
            return;

        gunAnim.SetTrigger("ReloadTrigger");
        isReloading = true;

        float speed = (Ranks.FastReload ? Ranks.SergeantReloadSpeed : 1f) * Races.ReloadSpeedMultiplier;
        gunAnim.speed = speed;
        gunAudio.pitch = speed;
        gunAudio.clip = reloadSound;
        gunAudio.Play();
    }

    private void Block()
    {
        if (!playerStats.canBlock || playerStats.isBlocking)
            return;

        shieldAudio.clip = shieldOpen;
        shieldAudio.Play();

        playerStats.isBlocking = true;
        playerStats.canBlock = false;
        shieldAnim.SetBool("shieldUp", true);
        shieldStatusText.text = "Shield Active";
        shieldCoroutine = StartCoroutine(ShieldRoutine());
    }

    public void Unblock()
    {
        if (!playerStats.isBlocking)
            return;

        shieldAudio.clip = shieldClose;
        shieldAudio.Play();

        playerStats.isBlocking = false;
        shieldAnim.SetBool("shieldUp", false);
        shieldStatusText.text = "Recharging...";

        if (shieldCoroutine != null)
        {
            StopCoroutine(shieldCoroutine);
            shieldCoroutine = null;
        }

        shieldCooldownBar.gameObject.SetActive(false);

        if (shieldCooldownRoutine != null)
            StopCoroutine(shieldCooldownRoutine);
        shieldCooldownRoutine = StartCoroutine(ShieldCooldown());
    }

    // ---------------------------------------------------------------- Headshots
    // Body hit: white X. Headshot: yellow X and extra damage. Kill: big red X and an ARREST / DOWN tag (see Juice).

    private const float HeadshotGunMultiplier = 2f;
    private const float HeadshotBatonMultiplier = 1.5f;
    private bool markerHeadshot;

    /// <summary>True while a headshot is being applied (enemies call Hitmarker during it).</summary>
    public bool LastHitWasHeadshot => markerHeadshot;

    private bool hittingCivilian;

    private void CountHit()
    {
        if (currentWeapon == WeaponType.Gun)
            ShiftStats.ShotsHit++;
        if (markerHeadshot)
            ShiftStats.Headshots++;
    }

    // ---------------------------------------------------------------- Orc hitboxes
    // The orcs' body capsule is much wider than the orc (radius ~0.8 m on the melee orc), so shots
    // that only passed near one counted as hits, and a shot at the head stopped on the capsule's
    // surface well in front of the face (too far from the head bone to count as a headshot).
    // Gun shots now pass through that capsule unless they come within a body's width of the orc's
    // spine, and headshots are judged by how close the shot's line passes to the head.

    private const float OrcBodyRadius = 0.5f;
    private static readonly RaycastHit[] gunHits = new RaycastHit[16];

    private static bool IsOrcBody(Collider c) =>
        c is CapsuleCollider && (c.CompareTag("MeleeOrcEnemy") || c.CompareTag("RangedOrcEnemy"));

    private static bool GunRaycast(Ray ray, float range, out RaycastHit best)
    {
        best = default;
        // Triggers (crime zones, catch radiuses, district volumes) aren't bodies: shots pass through
        int n = Physics.RaycastNonAlloc(ray, gunHits, range, WeaponRaycastMask, QueryTriggerInteraction.Ignore);
        if (n == 0)
            return false;
        System.Array.Sort(gunHits, 0, n, HitDistanceOrder.Instance);
        Transform skipped = null;
        for (int i = 0; i < n; i++)
        {
            RaycastHit h = gunHits[i];
            if (h.collider == null)
                continue;
            if (skipped != null && h.collider.transform.IsChildOf(skipped))
                continue; // the same orc's arm or leg, after missing its body
            if (IsOrcBody(h.collider) && !RayNearSpine(ray, h.collider.transform))
            {
                skipped = h.collider.transform;
                continue;
            }
            // Humans, elves, goblins and pedestrians: the shot has to touch the body itself, not
            // just the capsule around it (see BodyFit.Test)
            BodyFit body = IsOrcBody(h.collider) ? null : BodyFit.Of(h.collider);
            if (body != null && body.Test(ray, range, GunSlack) == BodyFit.Hit.Miss)
            {
                skipped = h.collider.transform;
                continue;
            }
            best = h;
            return true;
        }
        return false;
    }

    private const float GunSlack = 0.03f;
    private const float MeleeSlack = 0.2f;

    /// <summary>
    /// The baton: the first thing on the centre line, or if that misses, anything just beside it (a
    /// swing is a little forgiving). Body capsules only count where the swing reaches the body.
    /// </summary>
    private static bool MeleeRaycast(Ray ray, float range, out RaycastHit hit)
    {
        if (Physics.Raycast(ray, out hit, range, WeaponRaycastMask, QueryTriggerInteraction.Ignore) && MeleeTouches(ray, range, hit))
            return true;
        return Physics.SphereCast(ray, 0.2f, out hit, range, WeaponRaycastMask, QueryTriggerInteraction.Ignore) && MeleeTouches(ray, range, hit);
    }

    private static bool MeleeTouches(Ray ray, float range, RaycastHit hit)
    {
        BodyFit body = IsOrcBody(hit.collider) ? null : BodyFit.Of(hit.collider);
        return body == null || body.Test(ray, range, MeleeSlack) != BodyFit.Hit.Miss;
    }

    private sealed class HitDistanceOrder : System.Collections.Generic.IComparer<RaycastHit>
    {
        public static readonly HitDistanceOrder Instance = new HitDistanceOrder();
        public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
    }

    // Does the shot pass within a body's width of the line from the orc's feet to its head?
    private static bool RayNearSpine(Ray ray, Transform orc)
    {
        Vector3 feet = orc.position;
        Vector3 top = FindBone(orc, "Head", out Transform head) ? head.position : feet + orc.up * 2.2f;
        for (int s = 0; s <= 10; s++)
            if (DistanceToRay(ray, Vector3.Lerp(feet, top, s / 10f)) < OrcBodyRadius)
                return true;
        return false;
    }

    private static float DistanceToRay(Ray ray, Vector3 p)
    {
        Vector3 d = p - ray.origin;
        if (Vector3.Dot(d, ray.direction) < 0f)
            return d.magnitude;
        return Vector3.Cross(d, ray.direction).magnitude;
    }

    /// <summary>Gun shots: also a headshot when the shot's line passes through the orc's head, even
    /// if it stopped on the outside of the body capsule first.</summary>
    private static bool IsHeadshot(RaycastHit hit, Ray ray, float range, float slack)
    {
        // Fitted bodies: did the line pass through the head itself?
        BodyFit body = hit.collider != null && !IsOrcBody(hit.collider) ? BodyFit.Of(hit.collider) : null;
        if (body != null)
        {
            BodyFit.Hit part = body.Test(ray, range, slack * 0.5f);
            if (part != BodyFit.Hit.Unknown)
                return part == BodyFit.Hit.Head;
        }
        if (IsHeadshot(hit))
            return true;
        // Any part of an orc (its body capsule, or an arm or shoulder collider in front of the head,
        // which used to be judged by the hit point only and miss real headshots): did the line pass
        // through its head?
        Transform orc = OrcRoot(hit.collider);
        if (orc == null)
            return false;
        if (!FindBone(orc, "Head", out Transform h) || !FindBone(orc, "Neck", out Transform neck))
            return false;
        float neckToHead = Vector3.Distance(h.position, neck.position);
        Vector3 centre = h.position + (h.position - neck.position).normalized * neckToHead * 0.6f;
        float radius = Mathf.Max(0.22f, 1.4f * neckToHead);
        return DistanceToRay(ray, centre) < radius;
    }

    private static Transform OrcRoot(Collider c)
    {
        if (c == null) return null;
        MeleeOrcEnemy m = c.GetComponentInParent<MeleeOrcEnemy>();
        if (m != null) return m.transform;
        RangedOrcEnemy r = c.GetComponentInParent<RangedOrcEnemy>();
        return r != null ? r.transform : null;
    }

    private static bool IsHeadshot(RaycastHit hit)
    {
        if (hit.collider == null)
            return false;
        // Humanoid enemies: close to the head bone
        Animator anim = hit.collider.GetComponentInParent<Animator>();
        if (anim != null && anim.isHuman)
        {
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
                return hit.collider.transform == head || hit.collider.transform.IsChildOf(head)
                    || hit.point.y > head.position.y - 0.12f && (hit.point - head.position).sqrMagnitude < 0.3f * 0.3f;
        }
        // Rigs without a humanoid avatar (the orcs): find the head and neck bones by name. The hit
        // is often on the ragdoll's own small head collider, which the check below can't use.
        if (anim != null && FindBone(anim.transform, "Head", out Transform h) && FindBone(anim.transform, "Neck", out Transform neck))
        {
            if (hit.collider.transform == h || hit.collider.transform.IsChildOf(h))
                return true;
            float size = Mathf.Max(0.3f, 2.5f * Vector3.Distance(h.position, neck.position)); // big orcs, big heads
            return hit.point.y > neck.position.y && (hit.point - h.position).sqrMagnitude < size * size;
        }
        // Anything else: the top 15% of its collider
        Bounds b = hit.collider.bounds;
        return b.size.y > 0.5f && hit.point.y > b.max.y - b.size.y * 0.15f;
    }

    // A bone named like "...Head" or "...:Head" (not "HeadTop_End")
    private static bool FindBone(Transform root, string name, out Transform bone)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>())
        {
            string n = t.name;
            if ((n == name || n.EndsWith("_" + name) || n.EndsWith(":" + name)) && !n.Contains("Ctrl")) // not the unused control rig
            {
                bone = t;
                return true;
            }
        }
        bone = null;
        return false;
    }

    public void Hitmarker()
    {
        if (EnemySync.ApplyingRemoteHit)
            return; // the teammate who hit it gets the hitmarker, not the host
        if (hitmarkerRoutine != null)
            StopCoroutine(hitmarkerRoutine);
        CountHit();
        if (currentWeapon == WeaponType.Melee) Juice.BatonHit(false);

        // A small X at the crosshair (yellow on a headshot); baton hits and headshots freeze a few frames
        Juice.Hit(markerHeadshot, false, null);
        if (markerHeadshot || currentWeapon == WeaponType.Melee)
            Juice.HitStop();
    }

    public void Deathmarker()
    {
        if (EnemySync.ApplyingRemoteHit)
            return;
        if (deathmarkerRoutine != null)
            StopCoroutine(deathmarkerRoutine);
        if (hitmarkerRoutine != null)
        {
            StopCoroutine(hitmarkerRoutine); // the kill marker replaces it
            hitmarkerRoutine = null;
            hitmarkerImage.enabled = false;
        }
        CountHit();
        if (currentWeapon == WeaponType.Melee) Juice.BatonHit(true);
        if (hittingCivilian)
            ShiftStats.Civilians++;
        else
        {
            ShiftStats.Kills++;
            ShiftStats.LastKillTime = Time.unscaledTime;
        }

        // Big red X; a baton takedown is an ARREST, a gun one is DOWN
        bool baton = currentWeapon == WeaponType.Melee;
        Juice.Hit(markerHeadshot, true, hittingCivilian ? null : baton ? "ARREST" : "DOWN");
        if (baton && !hittingCivilian)
            Juice.Arrest(false);
        Juice.HitStop(0.06f);
    }

    private void SwitchWeapon(WeaponType type)
    {
        currentWeapon = type;

        weaponTypeAnim.SetTrigger("WeaponSwitch");
        CancelReload();

        bool gunActive = type == WeaponType.Gun;
        bool meleeActive = type == WeaponType.Melee;

        gunAnim.enabled = gunActive;
        gun.SetActive(gunActive);

        meleeAnim.enabled = meleeActive;
        melee.SetActive(meleeActive);
    }

    private IEnumerator ShakeCamera()
    {
        if (!GameSettings.On(GameSettings.CameraShake))
            yield break;

        float elapsed = 0f;

        while (elapsed < shakeDuration)
        {
            float shakeX = Random.Range(-shakeMagnitude, shakeMagnitude);
            float shakeY = Random.Range(-shakeMagnitude, shakeMagnitude);

            if (fpController != null)
                fpController.externalShakeOffset = new Vector3(shakeX, shakeY, 0);

            elapsed += Time.deltaTime;
            yield return null;
        }

        if (fpController != null)
            fpController.externalShakeOffset = Vector3.zero;
    }

    private IEnumerator ShieldRoutine()
    {
        float shieldTime = playerStats.shieldUpTime;
        float timer = shieldTime;

        shieldCooldownBar.fillAmount = 1f;
        shieldCooldownBar.gameObject.SetActive(true);

        while (timer > 0f)
        {
            timer -= Time.deltaTime;
            shieldCooldownBar.fillAmount = timer / shieldTime;
            yield return null;
        }

        shieldCoroutine = null;
        Unblock();
    }

    private IEnumerator ShieldCooldown()
    {
        playerStats.isShieldCooldown = true;
        float timer = playerStats.shieldDownTime;

        while (timer > 0f)
        {
            int tenths = Mathf.CeilToInt(timer * 10f);
            if (tenths != shownShieldCooldownTenths)
            {
                shownShieldCooldownTenths = tenths;
                shieldStatusText.text = "Cooldown: " + timer.ToString("F1") + "s";
            }
            timer -= Time.deltaTime;
            yield return null;
        }

        shieldCooldownRoutine = null;
        playerStats.canBlock = true;
        playerStats.isShieldCooldown = false;
        shieldStatusText.text = "Shield Ready";
    }

    public void CancelShieldCooldown()
    {
        if (shieldCooldownRoutine != null)
        {
            StopCoroutine(shieldCooldownRoutine);
            shieldCooldownRoutine = null;
        }

        playerStats.canBlock = true;
        playerStats.isShieldCooldown = false;
        shieldStatusText.text = "Shield Ready";
    }

    private readonly Dictionary<Image, Vector3> markerScales = new Dictionary<Image, Vector3>();

    // Pops in slightly big and settles, then fades out
    private IEnumerator ShowMarker(Image marker, float duration, System.Action onFinished)
    {
        if (!markerScales.TryGetValue(marker, out Vector3 baseScale))
            markerScales[marker] = baseScale = marker.rectTransform.localScale;
        Color c = marker.color;
        float total = Mathf.Max(duration, 0.18f);
        marker.enabled = true;
        for (float t = 0f; t < total; t += Time.unscaledDeltaTime)
        {
            float k = t / total;
            marker.rectTransform.localScale = baseScale * Mathf.Lerp(1.45f, 1f, Mathf.Clamp01(k * 3f));
            marker.color = new Color(c.r, c.g, c.b, c.a * (k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f));
            yield return null;
        }
        marker.rectTransform.localScale = baseScale;
        marker.color = c;
        marker.enabled = false;
        onFinished();
    }

    public void ResetWeaponState()
    {
        isReloading = false;
        EndReloadSpeed();

        gunAnim.ResetTrigger("ReloadTrigger");
        gunAnim.ResetTrigger("ShootTrigger");
        gunAnim.SetBool("IsSprintingBool", false);
        gunAnim.Play("Idle", 0);

        gunAudio.Stop();

        SwitchWeapon(WeaponType.Gun);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("NoWeaponZone"))
            return;

        noWeaponZones.Add(other);
        if (!inNoWeaponZone)
        {
            inNoWeaponZone = true;
            if (currentWeapon != WeaponType.None)
                lastHeldWeapon = currentWeapon;
            SwitchWeapon(WeaponType.None);
            noWeaponAlert.text = ""; // the HUD's weapon card shows SAFE ZONE (HudTheme)
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("NoWeaponZone"))
            return;

        noWeaponZones.Remove(other);
        CheckLeftNoWeaponZone();
    }

    // Unity doesn't send OnTriggerExit when you're moved out of a trigger with your collider off
    // (spawn points, respawn, teleports) or when the zone itself is switched off, so double-check
    private void PruneNoWeaponZones()
    {
        if (!inNoWeaponZone)
            return;

        Vector3 position = fpController != null ? fpController.transform.position : transform.position;
        noWeaponZones.RemoveWhere(zone =>
        {
            if (zone == null || !zone.enabled || !zone.gameObject.activeInHierarchy)
                return true;
            Bounds b = zone.bounds;
            b.Expand(2f);
            return !b.Contains(position);
        });
        CheckLeftNoWeaponZone();
    }

    private void CheckLeftNoWeaponZone()
    {
        if (!inNoWeaponZone || noWeaponZones.Count > 0)
            return;

        inNoWeaponZone = false;
        SwitchWeapon(lastHeldWeapon == WeaponType.None ? WeaponType.Melee : lastHeldWeapon);
        noWeaponAlert.text = "";
    }
}
