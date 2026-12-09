using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Every scrolling list in the game gets a draggable scroll bar and a usable mouse wheel, without
/// editing each scene. When a scene loads (shops load on top of the city too): the camo and car
/// shop lists, which just ran off their panels, are made scrollable (<see cref="ListScroller"/>),
/// and any vertical ScrollRect without a scroll bar gets one. Lists built later in code add their
/// own (<see cref="RuntimeUI.AddScrollbar"/>).
/// </summary>
public static class ScrollbarsEverywhere
{
    private const float MinWheelSpeed = 25f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // The shops' lists aren't scroll views: they just run off the bottom of their panel
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (CamoShopUI camo in root.GetComponentsInChildren<CamoShopUI>(true))
                WrapList(camo.camoListContainer as RectTransform, "Background", 70f, 10f);
            foreach (CarShopUI cars in root.GetComponentsInChildren<CarShopUI>(true))
                WrapList(cars.carListContainer as RectTransform, "Background_One", 80f, 30f);
        }

        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (ScrollRect scroll in root.GetComponentsInChildren<ScrollRect>(true))
            {
                if (!scroll.vertical)
                    continue;
                if (scroll.scrollSensitivity < MinWheelSpeed)
                    scroll.scrollSensitivity = MinWheelSpeed; // Unity's default (1) barely moves
                if (scroll.verticalScrollbar == null)
                    RuntimeUI.AddScrollbar(scroll);
            }
    }

    private static void WrapList(RectTransform list, string panelName, float topInset, float bottomInset)
    {
        if (list == null || list.parent == null)
            return;
        var panel = list.parent.Find(panelName) as RectTransform;
        if (panel != null)
            ListScroller.Wrap(list, panel, topInset, bottomInset);
    }
}
