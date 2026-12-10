using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Saves pictures of MainScene from a few spots (Logs/CityShots), to check how the ground looks
/// without playing. From the command line (no -batchmode, it needs a GPU):
///   Unity.exe -projectPath . -executeMethod CityShots.RunAndQuit
/// </summary>
public static class CityShots
{
    private const string Folder = "Logs/CityShots";

    [MenuItem("Tools/Clocked In/Elevation/Save City Pictures")]
    public static void Run() => Shoot();

    public static void RunAndQuit()
    {
        try { Shoot(); }
        finally { EditorApplication.Exit(0); }
    }

    private static void Shoot()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity", OpenSceneMode.Single);
        Directory.CreateDirectory(Folder);
        Physics.SyncTransforms();

        var go = new GameObject("CityShotsCamera");
        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = 60f;
        cam.farClipPlane = 3000f;
        cam.nearClipPlane = 0.1f;
        var rt = new RenderTexture(1600, 900, 24);
        cam.targetTexture = rt;

        // name, look-from (x, z, height above ground), look-at (x, z, height above ground)
        Shot(cam, rt, "01_overview", new Vector3(-250f, 0f, -450f), 220f, new Vector3(120f, 0f, -60f), 0f);
        Shot(cam, rt, "02_overview_north", new Vector3(450f, 0f, 380f), 160f, new Vector3(60f, 0f, -60f), 0f);
        Shot(cam, rt, "03_ramp_up_from_city", new Vector3(-0.5f, 0f, -130f), 2f, new Vector3(-0.5f, 0f, -260f), 1.5f);
        Shot(cam, rt, "04_ramp_down_from_top", new Vector3(-0.5f, 0f, -270f), 2.2f, new Vector3(-0.5f, 0f, -130f), 1.5f);
        Shot(cam, rt, "05_bank_side", new Vector3(70f, 0f, -170f), 4f, new Vector3(-40f, 0f, -250f), 2f);
        Shot(cam, rt, "06_casino", new Vector3(-150f, 0f, -350f), 6f, new Vector3(-173f, 0f, -389f), 3f);
        Shot(cam, rt, "07_east_edge", new Vector3(230f, 0f, -330f), 3f, new Vector3(90f, 0f, -330f), 2f);
        Shot(cam, rt, "08_plateau_aerial", new Vector3(-50f, 0f, -120f), 70f, new Vector3(-50f, 0f, -300f), 0f);
        Shot(cam, rt, "11_top_band_west", new Vector3(-90f, 0f, -200f), 80f, new Vector3(-90f, 0f, -199.9f), 0f);
        Shot(cam, rt, "12_top_band_mid", new Vector3(20f, 0f, -200f), 80f, new Vector3(20f, 0f, -199.9f), 0f);
        Shot(cam, rt, "09_industrial", new Vector3(300f, 0f, 0f), 30f, new Vector3(380f, 0f, 140f), 0f);
        Shot(cam, rt, "10_side_low", new Vector3(100f, 0f, -150f), 1.7f, new Vector3(100f, 0f, 50f), 1.7f);

        // Height profiles along two long roads, to see how much they go up and down
        var sb = new System.Text.StringBuilder();
        sb.Append("x=-0.5 by z: ");
        for (float z = -400f; z <= 400f; z += 20f) sb.Append($"{z:F0}:{GroundY(new Vector3(-0.5f, 0f, z)):F1} ");
        sb.Append("\nz=-330 by x: ");
        for (float x = -300f; x <= 300f; x += 15f) sb.Append($"{x:F0}:{GroundY(new Vector3(x, 0f, -330f)):F1} ");
        File.WriteAllText(Path.Combine(Folder, "profiles.txt"), sb.ToString());

        cam.targetTexture = null;
        Object.DestroyImmediate(go);
        rt.Release();
        Debug.Log("[CityShots] saved to " + Folder);
    }

    private static void Shot(Camera cam, RenderTexture rt, string name, Vector3 from, float fromUp, Vector3 at, float atUp)
    {
        from.y = GroundY(from) + fromUp;
        at.y = GroundY(at) + atUp;
        cam.transform.position = from;
        cam.transform.LookAt(at);
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(Path.Combine(Folder, name + ".png"), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    private static float GroundY(Vector3 p)
    {
        // highest solid ground that isn't a roof: from just above any hills, keep the lowest hit
        // that is a road / terrain / sidewalk-ish (thin) surface
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(p.x, 300f, p.z), Vector3.down, 400f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MinValue;
        foreach (RaycastHit h in hits)
            if (h.collider is TerrainCollider || h.collider.bounds.size.y < 1f)
                best = Mathf.Max(best, h.point.y);
        return best == float.MinValue ? 0f : best;
    }
}
