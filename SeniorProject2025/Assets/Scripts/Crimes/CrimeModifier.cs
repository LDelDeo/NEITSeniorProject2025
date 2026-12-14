using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

/// <summary>
/// A twist on some crimes so they don't all play the same:
///   Rush Job     - clear it before the clock runs out for +50%
///   Armored      - the suspects take much more to put down, +40%
///   Clean Sweep  - clear it without taking a hit for +60%
///   Getaway Pro  - the reckless driver is faster, +40%
/// Online, everyone rolls the same twist from the crime's id, so teammates see the same thing.
/// </summary>
public class CrimeModifier : MonoBehaviour
{
    public enum Kind { None, Rush, Armored, Clean, Swift }

    public Kind kind;
    public int tier;
    public float timeLimit;   // Rush: seconds
    public bool lost;         // Rush ran out / Clean took a hit: the bonus is gone

    private float startTime;
    private float lastHealth = -1f;
    private float scanTimer;
    private readonly HashSet<Component> armored = new HashSet<Component>();
    private bool announced;

    private static readonly string[] EnemyTypes = { "MeleeOrcEnemy", "RangedOrcEnemy", "MeleeHumanEnemy", "RangedHumanEnemy" };

    /// <summary>Roll a twist for a fresh crime (about 4 in 10 get one, 2 in 10 of the easy Tier I ones). Same seed, same twist.</summary>
    public static void Roll(GameObject crime, string key, int tier, int seed)
    {
        if (crime == null)
            return;
        if (key == StationSiege.Key)
            return; // the Final Stand is hard enough as it is: no twists
        var rng = new System.Random(seed);
        bool pursuit = key == PursuitCrime.Key;
        bool fight = !pursuit && tier >= 2; // crimes with suspects to put down

        Kind k = Kind.None;
        if (rng.NextDouble() < (tier <= 1 ? 0.2 : 0.4) && GameSave.GetInt("FirstShiftStep", 0) >= 99) // none during the first-shift briefing
        {
            var options = new List<Kind> { Kind.Rush };
            if (pursuit) options.Add(Kind.Swift);
            if (fight) { options.Add(Kind.Armored); options.Add(Kind.Clean); }
            k = options[rng.Next(options.Count)];
        }

        CrimeModifier m = crime.GetComponent<CrimeModifier>();
        if (k == Kind.None)
        {
            if (m != null) Destroy(m);
            return;
        }
        if (m == null)
            m = crime.AddComponent<CrimeModifier>();
        m.kind = k;
        m.tier = tier;
        m.timeLimit = pursuit ? 100f : CasinoHeist.IsKey(key) ? 300f : tier <= 1 ? 80f : tier == 2 ? 120f : 160f;
    }

    public static CrimeModifier Of(GameObject crime) => crime != null ? crime.GetComponent<CrimeModifier>() : null;

    /// <summary>What a stop pays on top (1 when there's no twist or the bonus was lost).</summary>
    public static float PayMultiplier(GameObject crime)
    {
        CrimeModifier m = Of(crime);
        if (m == null || m.lost) return 1f;
        switch (m.kind)
        {
            case Kind.Rush: return 1.5f;
            case Kind.Armored: return 1.4f;
            case Kind.Clean: return 1.6f;
            case Kind.Swift: return 1.4f;
            default: return 1f;
        }
    }

    public static string Title(Kind k)
    {
        switch (k)
        {
            case Kind.Rush: return "Rush Job";
            case Kind.Armored: return "Armored";
            case Kind.Clean: return "Clean Sweep";
            case Kind.Swift: return "Getaway Pro";
            default: return "";
        }
    }

    private static string Rule(Kind k)
    {
        switch (k)
        {
            case Kind.Rush: return "clear it in time for +50%";
            case Kind.Armored: return "tough suspects, +40%";
            case Kind.Clean: return "take no hits for +60%";
            case Kind.Swift: return "a faster getaway, +40%";
            default: return "";
        }
    }

    /// <summary>For the results card and chat: " (Rush Job +50%)", or " (Rush Job missed)".</summary>
    public static string Suffix(GameObject crime)
    {
        CrimeModifier m = Of(crime);
        if (m == null || m.kind == Kind.None) return "";
        if (m.lost) return " (" + Title(m.kind) + " missed)";
        return " (" + Title(m.kind) + " +" + Mathf.RoundToInt((PayMultiplier(crime) - 1f) * 100f) + "%)";
    }

    /// <summary>The live tag for the ACTIVE CRIMES row.</summary>
    public static string HudTag(GameObject crime)
    {
        CrimeModifier m = Of(crime);
        if (m == null || m.kind == Kind.None) return "";
        string c = m.lost ? "#8A9099" : "#FFC24D";
        string t = Title(m.kind).ToUpperInvariant();
        if (m.kind == Kind.Rush && !m.lost)
        {
            int left = Mathf.CeilToInt(m.Remaining);
            t += " " + left / 60 + ":" + (left % 60).ToString("00");
        }
        if (m.lost) t += " ✗";
        return "  <size=70%><color=" + c + ">" + t + "</color></size>";
    }

    public float Remaining => Mathf.Max(0f, timeLimit - (Time.time - startTime));

    private void Start()
    {
        startTime = Time.time;
        if (kind == Kind.Rush && LocalPlayer.Transform != null)
        {
            float away = Vector3.Distance(LocalPlayer.Transform.position, transform.position);
            if (away < 60f) { kind = Kind.None; Destroy(this); return; } // right next to you: no race to win
            timeLimit += away / 7f; // fair for far-off calls
        }
        if (kind == Kind.Swift)
        {
            PursuitCrime p = GetComponent<PursuitCrime>();
            if (p != null) p.SpeedMultiplier = 1.18f;
        }
    }

    private void Update()
    {
        if (kind == Kind.None)
            return;

        if (!announced && Time.time - startTime > 0.2f)
        {
            announced = true;
            if (!(kind == Kind.Armored && armored.Count == 0 && NoEnemies()))
                MultiplayerToast.Show(Title(kind).ToUpperInvariant() + ": " + Rule(kind));
        }

        if (lost)
            return;

        switch (kind)
        {
            case Kind.Rush:
                if (Remaining <= 0f)
                {
                    lost = true;
                    MultiplayerToast.Show("Rush Job: out of time, normal pay");
                }
                break;

            case Kind.Clean:
                PlayerHealth h = LocalPlayer.Health;
                if (h != null && h.playerStats != null)
                {
                    float now = h.playerStats.health;
                    if (lastHealth >= 0f && now < lastHealth - 0.01f)
                    {
                        lost = true;
                        MultiplayerToast.Show("Clean Sweep: you took a hit, normal pay");
                    }
                    lastHealth = now;
                }
                break;

            case Kind.Armored:
                // Enemies can arrive later (heist waves), so keep toughening new ones
                if ((scanTimer -= Time.deltaTime) <= 0f)
                {
                    scanTimer = 0.5f;
                    ToughenEnemies();
                }
                break;
        }
    }

    private bool NoEnemies()
    {
        foreach (string t in EnemyTypes)
        {
            System.Type type = System.Type.GetType(t);
            if (type != null && GetComponentsInChildren(type, true).Length > 0)
                return false;
        }
        return true;
    }

    private void ToughenEnemies()
    {
        foreach (string t in EnemyTypes)
        {
            System.Type type = System.Type.GetType(t);
            if (type == null) continue;
            FieldInfo health = type.GetField("health", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            FieldInfo max = type.GetField("maxHealth", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (health == null) continue;
            foreach (Component c in GetComponentsInChildren(type, true))
            {
                if (armored.Contains(c)) continue;
                float hp = (float)health.GetValue(c);
                if (hp <= 0f) continue; // not started yet (or already down)
                armored.Add(c);
                health.SetValue(c, hp * 1.75f);
                if (max != null) max.SetValue(c, (float)max.GetValue(c) * 1.75f);
                c.transform.localScale *= 1.12f; // they look the part
            }
        }
    }
}
