using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Batch probe: lists each character prefab's skinned parts, their materials and colours.</summary>
public static class LookProbe
{
    private static readonly string[] Prefabs =
    {
        "Assets/Prefabs/NPCs/Goblins/GoblinGraffitiEnemy.prefab",
        "Assets/Prefabs/NPCs/HumansElves/MeleeHumanEnemy.prefab",
        "Assets/Prefabs/NPCs/HumansElves/RangedHumanEnemy.prefab",
        "Assets/Prefabs/NPCs/Orcs/MeleeOrcEnemy.prefab",
        "Assets/Prefabs/NPCs/Orcs/RangedOrcEnemy.prefab",
        "Assets/Prefabs/NPCs/CityNPCs/Elves/WalkingElfNPC.prefab",
        "Assets/Prefabs/NPCs/CityNPCs/Humans/IdleHumanNPC.prefab",
        "Assets/Prefabs/NPCs/CityNPCs/Humans/WalkingHumanNPC.prefab",
        "Assets/Prefabs/NPCs/CityNPCs/Orcs/IdleOrcNPC1.prefab",
        "Assets/Prefabs/NPCs/CityNPCs/Orcs/IdleOrcNPC2.prefab",
        "Assets/Prefabs/NPCs/CityNPCs/Orcs/WalkingOrcNPC.prefab",
        "Assets/Prefabs/Crimes/Tier2/Vandalism.prefab",
        "Assets/Prefabs/Crimes/Tier2/Assault.prefab",
        "Assets/Prefabs/Crimes/Tier1/Graffiti.prefab",
        "Assets/Prefabs/Crimes/Tier2/DrugDeal.prefab",
        "Assets/Prefabs/Crimes/Tier3/ArmedRobbery.prefab",
        "Assets/Prefabs/Crimes/Tier3/BombPlant.prefab",
        "Assets/3D Models/Charecters/ElvesGoblins/Elves/ElfGraffitiArtist.fbx",
        "Assets/3D Models/Charecters/OrcsOgres/Orcs/Orc6.fbx",
    };

    private static bool IsEnemy(MonoBehaviour mb) =>
        mb is MeleeHumanEnemy || mb is MeleeOrcEnemy || mb is RangedHumanEnemy || mb is RangedOrcEnemy || mb is GoblinGraffitiEnemy;

    // Renders each character (enemies with their crime look applied) front and back, to Logs/Looks/
    public static void Render()
    {
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects);
        if (Directory.Exists("Logs/Looks")) Directory.Delete("Logs/Looks", true);
        Directory.CreateDirectory("Logs/Looks");
        UnityEngine.Rendering.GraphicsSettings.useScriptableRenderPipelineBatching = false;
        Camera cam = Camera.main;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
        cam.fieldOfView = 30f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.5f);
        Light sun = Object.FindFirstObjectByType<Light>();
        sun.transform.rotation = Quaternion.Euler(35f, 160f, 0f);
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        for (int n = 0; n < Prefabs.Length; n++)
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs[n]);
            if (src == null) continue;
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var focuses = new System.Collections.Generic.List<Transform>();
            foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>())
            {
                if (!IsEnemy(mb)) continue;
                focuses.Add(mb.transform);
                EnemyLook look = mb.gameObject.AddComponent<EnemyLook>();
                typeof(EnemyLook).GetMethod("Start", flags).Invoke(look, null);
                if (mb is MeleeHumanEnemy) typeof(EnemyLook).GetMethod("AddEyes", flags).Invoke(look, null);
            }
            if (focuses.Count == 0) focuses.Add(go.transform);
            Renderer[] all = go.GetComponentsInChildren<Renderer>();
            for (int f = 0; f < focuses.Count; f++)
            {
                Transform focus = focuses[f];
                foreach (Renderer r in all) r.enabled = r.transform.IsChildOf(focus) && !(r is ParticleSystemRenderer) && !(r is MeshRenderer);
                foreach (Renderer r in focus.GetComponentsInChildren<Renderer>())
                {
                    var mn = new StringBuilder();
                    foreach (Material m in r.sharedMaterials) mn.Append(m ? m.name + "=" + (m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString("F2") : "-") : "null").Append(" | ");
                    Debug.Log("[Look] " + src.name + " " + Rel(r.transform, go.transform) + " " + r.GetType().Name + " on=" + r.enabled + " shader=" + (r.sharedMaterial ? r.sharedMaterial.shader.name : "-") + " : " + mn);
                }
                Shoot(cam, focus, $"{n:00}_{src.name}_{f}");
            }
            Object.DestroyImmediate(go);
        }
    }

    private static void Shoot(Camera cam, Transform focus, string name)
    {
        {
            bool any = false;
            Bounds b = default;
            foreach (SkinnedMeshRenderer r in focus.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any) return;
            float h = Mathf.Max(0.5f, b.size.y);
            foreach (float yaw in new[] { 0f, 180f })
            {
                Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * focus.forward;
                cam.transform.position = b.center + dir * h * 2.4f + Vector3.up * h * 0.1f;
                cam.transform.LookAt(b.center);
                var rt = new RenderTexture(500, 800, 24);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(500, 800, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 500, 800), 0, 0);
                File.WriteAllBytes($"Logs/Looks/{name}_{(yaw == 0 ? "front" : "back")}.png", tex.EncodeToPNG());
                RenderTexture.active = null;
                cam.targetTexture = null;
            }
        }
    }

    public static void Probe()
    {
        var sb = new StringBuilder();
        foreach (string path in Prefabs)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            sb.AppendLine("== " + path + (go == null ? " MISSING" : ""));
            if (go == null) continue;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is SkinnedMeshRenderer)) continue;
                Mesh mesh = ((SkinnedMeshRenderer)r).sharedMesh;
                sb.Append("  ").Append(Rel(r.transform, go.transform)).Append(" [").Append(r.GetType().Name).Append("] mesh=")
                  .Append(mesh ? mesh.name + " sub" + mesh.subMeshCount + " rw" + mesh.isReadable + " src=" + AssetDatabase.GetAssetPath(mesh) : "none")
                  .Append(r.gameObject.activeInHierarchy ? "" : " (inactive)").AppendLine();
                if (r is SkinnedMeshRenderer smr && smr.bones != null)
                {
                    sb.Append("     bones:");
                    foreach (var b in smr.bones) if (b && (b.name.Contains("Arm") || b.name.Contains("Head") || b.name.Contains("Hand"))) sb.Append(' ').Append(b.name);
                    sb.AppendLine();
                }
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m == null) { sb.AppendLine("     " + i + ": null"); continue; }
                    string col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : m.HasProperty("_Color") ? m.color.ToString() : "-";
                    Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
                    int tris = mesh != null && i < mesh.subMeshCount ? (int)mesh.GetSubMesh(i).indexCount / 3 : -1;
                    sb.AppendLine($"     {i}: {m.name} shader={m.shader.name} col={col} tex={(tex ? tex.name : "none")} tris={tris}");
                }
            }
        }
        File.WriteAllText("Logs/LookProbe.txt", sb.ToString());
    }

    private static string Rel(Transform t, Transform root)
    {
        string s = t.name;
        while (t.parent != null && t != root) { t = t.parent; s = t.name + "/" + s; }
        return s;
    }
}
