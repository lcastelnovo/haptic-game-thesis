using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HapticResearch.EditorTools
{
    // Lancia la prova automatica del Level 3 (Level3SmokeTest) in Play Mode: apre il menu principale
    // ed entra in Play. Il test parte da solo se nella riga di comando c'e' -level3Smoke.
    //
    //   Unity -batchmode -nographics -projectPath . -executeMethod HapticResearch.EditorTools.Level3SmokeTool.Run -level3Smoke
    public static class Level3SmokeTool
    {
        private const string MenuScenePath = "Assets/Scenes/MainMenu.unity";

        // Apre il Level 3 gia' in Play Mode (per vederlo e provarlo a mano con la modalita' demo).
        public static void PlayLevel3()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Level3_Segment.unity", OpenSceneMode.Single);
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
