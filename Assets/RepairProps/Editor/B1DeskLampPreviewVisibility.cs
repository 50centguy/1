using BorderRepair.RepairProps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
internal static class B1DeskLampPreviewVisibility
{
    static B1DeskLampPreviewVisibility()
    {
        EditorApplication.delayCall += Refresh;
        EditorSceneManager.sceneOpened += (scene, mode) => HideShells(scene);
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode) Refresh();
        };
    }

    static void Refresh()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++) HideShells(SceneManager.GetSceneAt(i));
    }

    static void HideShells(Scene scene)
    {
        if (!scene.isLoaded || scene.path != Berth04Playable.InteriorArtScene || EditorApplication.isPlaying) return;
        var authoring = B1WorkshopAuthoring.FindInScene(scene);
        if (!authoring) return;
        foreach (var renderer in authoring.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (renderer.name != "BV2_Lamp" && !renderer.name.StartsWith("BV2_Lamp_")) continue;
            SceneVisibilityManager.instance.Hide(renderer.gameObject, false);
            SceneVisibilityManager.instance.DisablePicking(renderer.gameObject, false);
        }
    }
}
