#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.SceneManagement;
[InitializeOnLoad]
static class MoritaSharedIdleRun
{
    const string Dir=@"C:/Users/Administrator/Documents/Codex/2026-12-03/morita-overhead-service-arm/work/live-jp/take05";
    const string Test="BorderRepair.RepairProps.UI.Tests.MoritaSharedLiveAudit.BedsidePoseAndTimings";
    static TestRunnerApi api;
    static string last="";
    static double next;
    static MoritaSharedIdleRun() {
        if(Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess() || !Directory.Exists(Dir))return;
        EditorApplication.update+=Observe;
        api=ScriptableObject.CreateInstance<TestRunnerApi>();api.RegisterCallbacks(new Receipt());
    }
    static void Report(string s){if(s==last)return;last=s;File.AppendAllText(Path.Combine(Dir,"session.txt"),DateTime.Now.ToString("HH:mm:ss")+" "+s+"\n");}
    static void Observe(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(!File.Exists(Path.Combine(Dir,"request")) || File.Exists(Path.Combine(Dir,"started")))return;
        bool dirty=Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty);
        bool testing=(bool)typeof(TestRunnerApi).GetMethod("IsRunActive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        if(EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer || dirty || EditorApplication.isCompiling || EditorApplication.isUpdating || testing){
            Report("waiting: playing="+EditorApplication.isPlayingOrWillChangePlaymode+" dirty="+dirty+" building="+BuildPipeline.isBuildingPlayer+" tests="+testing);return;
        }
        if(UnityEditorInternal.InternalEditorUtility.isApplicationActive){Report("waiting: Unity is foreground");return;}
        File.WriteAllText(Path.Combine(Dir,"started"),"");
        const string a="MORITA_SHARED_RUN",b="BORDER_REPAIR_CYBER_SHOTS";
        SessionState.SetString("MoritaAuditPrevA",Environment.GetEnvironmentVariable(a)??"");SessionState.SetString("MoritaAuditPrevB",Environment.GetEnvironmentVariable(b)??"");
        Environment.SetEnvironmentVariable(a,Dir);Environment.SetEnvironmentVariable(b,Dir);
        Report("using existing idle background editor");
        var filter=new Filter{testMode=TestMode.PlayMode,testNames=new[]{Test}};
        api.Execute(new ExecutionSettings(filter));
    }
    sealed class Receipt:ICallbacks {
        public void RunStarted(ITestAdaptor t){}
        public void TestStarted(ITestAdaptor t){}
        public void TestFinished(ITestResultAdaptor r){}
        public void RunFinished(ITestResultAdaptor r){
            if(!File.Exists(Path.Combine(Dir,"started"))||File.Exists(Path.Combine(Dir,"results.xml")))return;
            TestRunnerApi.SaveResultToFile(r,Path.Combine(Dir,"results.xml"));
            Environment.SetEnvironmentVariable("MORITA_SHARED_RUN",SessionState.GetString("MoritaAuditPrevA",""));
            Environment.SetEnvironmentVariable("BORDER_REPAIR_CYBER_SHOTS",SessionState.GetString("MoritaAuditPrevB",""));
            Report("test runner finished");
        }
    }
}
#endif
