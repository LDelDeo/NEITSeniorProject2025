using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Shared fighting enemies for online co-op (Phase 3).
///
/// The host runs every crime's enemies (AI, health, attacks) and sends their position, facing and
/// animation ten times a second. On the other machines the same enemies are puppets: their AI is
/// switched off and they just follow the host. A teammate's hit on a puppet is sent to the host,
/// which applies it; deaths and shots are sent back to everyone.
///
/// Covers the enemies you fight (street fighters, drug dealers, orcs). The tier 1 graffiti goblin
/// you chase and cuff stays local to each player.
/// </summary>
public class EnemySync : MonoBehaviour
{
    /// <summary>True while the host applies a teammate's hit, so the host doesn't get the hitmarker.</summary>
    public static bool ApplyingRemoteHit;

    // Where the teammate whose hit is being applied is standing (for the knockback direction)
    private static Vector3 remoteHitterPosition;

    /// <summary>Where the hit on this enemy came from: the teammate who hit it, or you.</summary>
    public static Vector3 HitFrom(Transform enemy)
    {
        if (ApplyingRemoteHit)
            return remoteHitterPosition;
        Transform you = LocalPlayer.Transform;
        return you != null ? you.position : enemy.position - enemy.forward;
    }

    private const float SendInterval = 0.1f;
    // Enemies that haven't moved are only re-sent this often (saves traffic with 4 players)
    private const float FullRefreshInterval = 1f;
    private const float MoveEpsilon = 0.03f;
    private const float TurnEpsilon = 2f;
    private const float FollowSharpness = 12f;
    private const float MaxRemoteDamage = 20f;

    private static readonly System.Type[] EnemyTypes =
        { typeof(MeleeHumanEnemy), typeof(RangedHumanEnemy), typeof(MeleeOrcEnemy), typeof(RangedOrcEnemy) };

    private static readonly List<EnemySync> all = new List<EnemySync>();
    private static float nextSend;
    private static float nextFullRefresh;

    public CrimeInstance Crime { get; private set; }
    public int Index { get; private set; }
    public bool IsPuppet { get; private set; }
    public bool IsDead { get; private set; }

    private MonoBehaviour ai;
    private NavMeshAgent agent;
    private Animator animator;
    private string liveTag;
    private Vector3 targetPosition;
    private float targetYaw;
    private int appliedState;
    private bool hasState;
    private bool shownHostile;

    // Host: what was last sent for this enemy
    private Vector3 sentPosition;
    private float sentYaw;
    private int sentState;
    private bool sentHostile;
    private bool everSent;

    // ---------------------------------------------------------------- Setup

    public static void SetUp(CrimeInstance crime)
    {
        int index = 0;
        foreach (MonoBehaviour script in crime.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (script == null || System.Array.IndexOf(EnemyTypes, script.GetType()) < 0)
                continue;
            EnemySync sync = script.gameObject.AddComponent<EnemySync>();
            sync.Init(crime, index++, script);
        }
    }

    private void Init(CrimeInstance crime, int index, MonoBehaviour enemyScript)
    {
        Crime = crime;
        Index = index;
        ai = enemyScript;
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();
        liveTag = gameObject.tag;
        targetPosition = transform.position;
        targetYaw = transform.eulerAngles.y;
        crime.Enemies.Add(this);
        all.Add(this);

        if (CrimeNet.IsClient)
        {
            IsPuppet = true;
            ai.enabled = false; // the host thinks for it
            if (agent != null)
                agent.enabled = false;
        }
    }

    void OnDestroy()
    {
        all.Remove(this);
    }

    /// <summary>True on machines where this enemy is only following the host (its own attacks are off).</summary>
    public static bool IsPuppetEnemy(Component enemy)
    {
        if (!CrimeNet.IsClient || enemy == null)
            return false;
        EnemySync sync = enemy.GetComponent<EnemySync>();
        return sync != null && sync.IsPuppet;
    }

    private static EnemySync Find(int crimeId, int index)
    {
        if (!CrimeNet.TryGet(crimeId, out CrimeInstance crime))
            return null;
        foreach (EnemySync e in crime.Enemies)
            if (e != null && e.Index == index)
                return e;
        return null;
    }

    // ---------------------------------------------------------------- Every frame

    void Update()
    {
        if (IsDead)
            return;

        if (IsPuppet)
        {
            float k = 1f - Mathf.Exp(-FollowSharpness * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, targetPosition, k);
            Quaternion yaw = Quaternion.Euler(0f, targetYaw, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, yaw, k);
        }
        else if (CrimeNet.IsHost && (ai == null || !CompareTag(liveTag)))
        {
            // Died on the host (its script removes itself and the tag goes)
            IsDead = true;
            if (NetworkPlayer.Local != null && Crime != null)
                NetworkPlayer.Local.EnemyDiedRpc(Crime.Id, Index, !Crime.FoughtCorrectly());
        }
    }

    /// <summary>Host, from the host's own NetworkPlayer: send every live enemy's state.</summary>
    public static void HostTick()
    {
        if (!CrimeNet.IsHost || NetworkPlayer.Local == null || Time.time < nextSend)
            return;
        nextSend = Time.time + SendInterval;
        bool full = Time.time >= nextFullRefresh;
        if (full)
            nextFullRefresh = Time.time + FullRefreshInterval;

        var changed = new List<EnemySync>();
        foreach (EnemySync e in all)
        {
            if (e == null || e.IsDead || e.Crime == null)
                continue;
            int state = e.animator != null && e.animator.isActiveAndEnabled
                ? e.animator.GetCurrentAnimatorStateInfo(0).fullPathHash : 0;
            bool isHostile = e.IsHostileOnHost();
            Vector3 pos = e.transform.position;
            float yaw = e.transform.eulerAngles.y;
            bool moved = !e.everSent || (pos - e.sentPosition).sqrMagnitude > MoveEpsilon * MoveEpsilon
                || Mathf.Abs(Mathf.DeltaAngle(yaw, e.sentYaw)) > TurnEpsilon
                || state != e.sentState || isHostile != e.sentHostile;
            if (!moved && !full)
                continue;
            e.everSent = true;
            e.sentPosition = pos;
            e.sentYaw = yaw;
            e.sentState = state;
            e.sentHostile = isHostile;
            changed.Add(e);
        }
        int count = changed.Count;
        if (count == 0)
            return;

        var crimeIds = new int[count];
        var indices = new byte[count];
        var positions = new Vector3[count];
        var yaws = new float[count];
        var states = new int[count];
        var hostile = new bool[count];
        for (int i = 0; i < count; i++)
        {
            EnemySync e = changed[i];
            crimeIds[i] = e.Crime.Id;
            indices[i] = (byte)e.Index;
            positions[i] = e.sentPosition;
            yaws[i] = e.sentYaw;
            states[i] = e.sentState;
            hostile[i] = e.sentHostile;
        }
        NetworkPlayer.Local.EnemyStatesRpc(crimeIds, indices, positions, yaws, states, hostile);
    }

    // ---------------------------------------------------------------- Messages from the network

    public static void OnStates(int[] crimeIds, byte[] indices, Vector3[] positions, float[] yaws, int[] states, bool[] hostile)
    {
        if (!CrimeNet.IsClient)
            return;
        int n = Mathf.Min(Mathf.Min(crimeIds.Length, indices.Length), Mathf.Min(Mathf.Min(positions.Length, yaws.Length), Mathf.Min(states.Length, hostile.Length)));
        for (int i = 0; i < n; i++)
        {
            EnemySync e = Find(crimeIds[i], indices[i]);
            if (e == null || e.IsDead)
                continue;
            e.targetPosition = positions[i];
            e.targetYaw = yaws[i];
            e.ApplyState(states[i]);
            if (hostile[i])
                e.ShowHostile();
        }
    }

    // Host: has this enemy been set off? (each enemy script keeps a private isHostile)
    private bool IsHostileOnHost()
    {
        if (ai == null)
            return false;
        FieldInfo f = ai.GetType().GetField("isHostile", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        return f != null && f.GetValue(ai) is bool b && b;
    }

    // Client: the host's copy turned hostile, so show it here too (alert icon, drawn pistol)
    private void ShowHostile()
    {
        if (shownHostile || ai == null)
            return;
        shownHostile = true;
        MethodInfo m = ai.GetType().GetMethod("BecomeHostile", BindingFlags.Public | BindingFlags.Instance);
        if (m != null)
            m.Invoke(ai, null);
    }

    private void ApplyState(int stateHash)
    {
        if (animator == null || !animator.isActiveAndEnabled || stateHash == 0)
            return;
        if (hasState && stateHash == appliedState)
            return;
        hasState = true;
        appliedState = stateHash;
        if (animator.HasState(0, stateHash))
            animator.CrossFadeInFixedTime(stateHash, 0.1f, 0);
    }

    /// <summary>Client: the host says this enemy died.</summary>
    public static void OnDied(int crimeId, int index, bool crimeFailed)
    {
        EnemySync e = Find(crimeId, index);
        if (crimeFailed && e != null && e.Crime != null)
            e.Crime.MarkFailed(); // e.g. the host shot a street fighter: the whole team's clear pays nothing
        if (e == null || e.IsDead || !e.IsPuppet)
            return;
        e.IsDead = true;
        e.gameObject.tag = "Untagged";

        if (e.ai != null)
        {
            // The alert "!" over its head
            FieldInfo icon = e.ai.GetType().GetField("alertIconInstance", BindingFlags.NonPublic | BindingFlags.Instance);
            if (icon != null && icon.GetValue(e.ai) is GameObject go && go != null)
                Destroy(go);
            Destroy(e.ai);
        }

        NPCRagdoll ragdoll = e.GetComponent<NPCRagdoll>();
        if (ragdoll != null)
            ragdoll.Die();
    }

    /// <summary>Client: hit a shared enemy. Sends it to the host instead of applying it here.</summary>
    public static bool TryForwardHit(Collider col, bool baton, float damage)
    {
        if (!CrimeNet.IsClient || col == null)
            return false;
        EnemySync e = col.GetComponentInParent<EnemySync>();
        if (e == null || e.Crime == null)
            return false;
        // Shooting a human here fails the crime, same as offline (the host marks its copy too)
        if (!baton && !e.IsDead && (e.ai is MeleeHumanEnemy || e.ai is RangedHumanEnemy))
            e.Crime.MarkFailed();
        if (!e.IsDead)
        {
            e.Crime.LocalHelped = true;
            e.PlayHurt(); // straight away, no waiting for the host
        }
        if (!e.IsDead && NetworkPlayer.Local != null)
            NetworkPlayer.Local.EnemyHitRpc(e.Crime.Id, e.Index, baton, damage);
        return true;
    }

    /// <summary>Host: you hit one of a crime's enemies yourself, so you've helped with that crime.</summary>
    public static void NoteLocalHit(GameObject target)
    {
        if (!CrimeNet.Online || target == null)
            return;
        EnemySync e = target.GetComponentInParent<EnemySync>();
        if (e == null || e.Crime == null || e.IsDead)
            return;

        // Host: everyone else sees the blood and hears the hit
        if (CrimeNet.IsHost && NetworkPlayer.Local != null)
            NetworkPlayer.Local.EnemyHurtRpc(e.Crime.Id, e.Index);

        if (!ApplyingRemoteHit)
            e.Crime.LocalHelped = true;
    }

    /// <summary>Blood and a hurt sound on this machine's copy (the real hit happens on the host).</summary>
    public static void OnHurt(int crimeId, int index)
    {
        EnemySync e = Find(crimeId, index);
        if (e != null && e.IsPuppet && !e.IsDead)
            e.PlayHurt();
    }

    private void PlayHurt()
    {
        if (ai == null)
            return;
        System.Type t = ai.GetType();
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        foreach (string name in new[] { "bloodShed", "bloodSplat" })
            if (t.GetField(name, all)?.GetValue(ai) is ParticleSystem ps && ps != null)
                ps.Play();
        if (t.GetField("healthAudioSource", all)?.GetValue(ai) is AudioSource source && source != null
            && t.GetField("takeDamageSound", all)?.GetValue(ai) is AudioClip[] clips && clips.Length > 0)
            source.PlayOneShot(clips[Random.Range(0, clips.Length)]);
    }

    /// <summary>Host: a teammate hit one of the enemies. Applied exactly as if the host had hit it.</summary>
    public static void OnHit(int crimeId, int index, bool baton, float damage, ulong hitter)
    {
        if (!CrimeNet.IsHost)
            return;
        EnemySync e = Find(crimeId, index);
        FPShooting shooter = LocalPlayer.Shooting;
        if (e == null || e.IsDead || shooter == null)
            return;

        remoteHitterPosition = e.transform.position - e.transform.forward;
        foreach (NetworkPlayer p in NetworkPlayer.All)
            if (p != null && p.OwnerClientId == hitter)
                remoteHitterPosition = p.transform.position;

        damage = Mathf.Clamp(damage, 0f, MaxRemoteDamage);
        ApplyingRemoteHit = true;
        try
        {
            if (baton)
                shooter.ApplyBatonHit(e.gameObject, damage);
            else
                shooter.ApplyGunHit(e.gameObject, damage);
        }
        finally
        {
            ApplyingRemoteHit = false;
        }
    }

    /// <summary>Host: an enemy fired a bullet or boulder; everyone else sees it fly (it can't hurt them there).</summary>
    public static void ReportShot(Component enemy, Vector3 origin, Vector3 velocity)
    {
        if (!CrimeNet.IsHost || enemy == null || NetworkPlayer.Local == null)
            return;
        EnemySync e = enemy.GetComponent<EnemySync>();
        if (e != null && e.Crime != null)
            NetworkPlayer.Local.EnemyShotRpc(e.Crime.Id, e.Index, origin, velocity);
    }

    public static void OnShot(int crimeId, int index, Vector3 origin, Vector3 velocity)
    {
        EnemySync e = Find(crimeId, index);
        if (e == null || e.ai == null)
            return;

        GameObject prefab = null;
        if (e.ai is RangedHumanEnemy human)
            prefab = human.projectilePrefab;
        else if (e.ai is RangedOrcEnemy orc)
            prefab = orc.projectilePrefab;
        if (prefab == null)
            return;

        // No owner: this copy is just for show, the host's copy does the damage
        GameObject projectile = Instantiate(prefab, origin, Quaternion.identity);
        if (projectile.TryGetComponent(out Rigidbody rb))
            rb.linearVelocity = velocity;
    }
}
