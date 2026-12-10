using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

/// <summary>
/// Added to every crime spawned online: its shared id, and the hooks that keep the team's copies
/// of it in step (see <see cref="CrimeNet"/>).
/// </summary>
public class CrimeInstance : MonoBehaviour
{
    public int Id { get; private set; }
    public string PrefabName { get; private set; }
    public int Location { get; private set; }
    public readonly List<EnemySync> Enemies = new List<EnemySync>();

    /// <summary>True once you hit one of this crime's enemies. Only helpers get paid when a teammate clears it.</summary>
    public bool LocalHelped { get; set; }

    private bool quiet;
    private bool engageSent;
    private static bool quitting;

    public void Init(int id, string prefabName, int location)
    {
        Id = id;
        PrefabName = prefabName;
        Location = location;
    }

    void OnApplicationQuit() => quitting = true;

    // The crime's own trigger (same object as its Enter... script)
    void OnTriggerEnter(Collider other)
    {
        if (engageSent || !CrimeNet.IsClient || !other.CompareTag("Player"))
            return;
        engageSent = true;
        if (NetworkPlayer.Local != null)
            NetworkPlayer.Local.CrimeEngageRpc(Id);
    }

    /// <summary>Host: a teammate walked in, so the enemies turn on (same as when the host walks in).</summary>
    public void EngageEnemies()
    {
        foreach (EnemySync enemy in Enemies)
            if (enemy != null)
                enemy.gameObject.SendMessage("BecomeHostile", SendMessageOptions.DontRequireReceiver);
    }

    // The crime scripts (Assault, Vandalism, DrugDeal, Graffiti) each have a public crimeFoughtCorrectly
    private FieldInfo FoughtField(out MonoBehaviour owner)
    {
        foreach (MonoBehaviour script in GetComponents<MonoBehaviour>())
        {
            if (script == null)
                continue;
            FieldInfo f = script.GetType().GetField("crimeFoughtCorrectly", BindingFlags.Public | BindingFlags.Instance);
            if (f != null && f.FieldType == typeof(bool))
            {
                owner = script;
                return f;
            }
        }
        owner = null;
        return null;
    }

    /// <summary>False once this crime was handled the wrong way (e.g. shooting people in a fist fight).</summary>
    public bool FoughtCorrectly()
    {
        FieldInfo f = FoughtField(out MonoBehaviour owner);
        return f == null || (bool)f.GetValue(owner);
    }

    public void MarkFailed()
    {
        FieldInfo f = FoughtField(out MonoBehaviour owner);
        if (f != null)
            f.SetValue(owner, false);
    }

    /// <summary>This crime's ending is handled elsewhere (the pursuit): destroying it tells nobody.</summary>
    public void MarkQuiet() => quiet = true;

    /// <summary>A teammate ended this crime: remove our copy without telling anyone again.</summary>
    public void RemoveQuietly()
    {
        quiet = true;

        // The crimes' map markers ("exclamationPoint") can live outside the crime object
        foreach (MonoBehaviour script in GetComponents<MonoBehaviour>())
        {
            if (script == null)
                continue;
            FieldInfo field = script.GetType().GetField("exclamationPoint", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (field != null && field.FieldType == typeof(GameObject) && field.GetValue(script) is GameObject marker && marker != null)
                Destroy(marker);
        }
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        // Ignore scene changes and quitting: only a crime ending in play counts
        if (CrimeNet.Online && !quitting && !quiet && !gameObject.scene.isLoaded)
            Debug.Log("[CrimeNet] crime " + Id + " destroyed outside a loaded scene: not shared");
        if (quiet || quitting || !gameObject.scene.isLoaded || !CrimeNet.Online)
            return;
        CrimeNet.LocallyEnded(this);
    }
}
