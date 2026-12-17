using System;
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

[InitializeOnLoad]
internal static class ReceiverAudioValidation
{
    const string Pending = "B1.ReceiverAudioValidation.Pending";
    const string Finished = "B1.ReceiverAudioValidation.Finished";
    static readonly string Evidence = Environment.GetEnvironmentVariable("RX2317_CAPTURE_ROOT");
    static TestRunnerApi runner;

    static ReceiverAudioValidation()
    {
        if (string.IsNullOrEmpty(Evidence)) return;
        // Hub may inherit the capture output path. Only an intentional validation session may close the editor.
        if (!Application.isBatchMode && !Array.Exists(Environment.GetCommandLineArgs(),
                arg => string.Equals(arg, "-rx2317Capture", StringComparison.OrdinalIgnoreCase))) return;
        runner = ScriptableObject.CreateInstance<TestRunnerApi>();
        runner.RegisterCallbacks(new Results());
        EditorApplication.update += Update;
    }

    static void Update()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (SessionState.GetBool(Finished, false))
        {
            EditorApplication.Exit(SessionState.GetInt(Finished + ".ExitCode", 1));
            return;
        }
        if (SessionState.GetBool(Pending, false)) return;
        SessionState.SetBool(Pending, true);
        runner.Execute(new ExecutionSettings(new Filter
        {
            testMode = TestMode.PlayMode,
            testNames = new[]
            {
                "BorderRepair.RepairProps.UI.Tests.ReceiverStagedCleaningTests.ReceiverMarineIntake_CleansCoverAndRetests"
            }
        }));
    }

    sealed class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor testsToRun) {}
        public void TestStarted(ITestAdaptor test) {}
        public void TestFinished(ITestResultAdaptor result) {}
        public void RunFinished(ITestResultAdaptor result)
        {
            TestRunnerApi.SaveResultToFile(result, Path.Combine(Evidence, "results.xml"));
            Debug.Log($"[ReceiverAudioValidation] Passed {result.PassCount}, failed {result.FailCount}");
            SessionState.SetInt(Finished + ".ExitCode", result.FailCount == 0 && result.PassCount == 1 ? 0 : 2);
            SessionState.SetBool(Finished, true);
        }
    }
}