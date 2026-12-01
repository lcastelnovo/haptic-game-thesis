using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HapticResearch.EditorTools
{
    // Lancia la prova automatica del Level 4 (Level4SmokeTest) in Play Mode: apre il menu principale
    // ed entra in Play. Il test parte da solo se nella riga di comando c'e' -level4Smoke.
    //
    //   Unity -batchmode -nographics -projectPath . -executeMethod HapticResearch.EditorTools.Level4SmokeTool.Run -level4Smoke
    public static class Level4SmokeTool
    {
        private const string MenuScenePath = "Assets/Scenes/MainMenu.unity";

        // Apre il Level 4 gia' in Play Mode (per vederlo e provarlo a mano con la modalita' demo).
        public static void PlayLevel4()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Level4_Segment.unity", OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene(MenuScenePath, OpenSceneMode.Single);
            Debug.Log("[SMOKE] Avvio Play Mode dal menu principale");
            EditorApplication.isPlaying = true;
        }
    }
}
