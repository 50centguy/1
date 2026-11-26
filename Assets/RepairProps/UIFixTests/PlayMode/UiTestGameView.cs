#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairProps.UI.Tests
{
    // Screen.SetResolution does not resize the editor GameView. Keep test-only fixed presets reversible.
    public sealed class UiTestGameView : IDisposable
    {
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.FlattenHierarchy;
        readonly EditorWindow window;
        readonly object group;
        readonly PropertyInfo selection;
        readonly int previous;
        readonly List<object> added=new List<object>();
        static Type Type(string name)=>AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("UnityEditor."+name,false)).First(t=>t!=null);
        static object Call(object instance,string method,params object[] args)=>instance.GetType().GetMethod(method,Flags).Invoke(instance,args);
        public UiTestGameView()
        {
            var sizes=Type("GameViewSizes").GetProperty("instance",Flags).GetValue(null);
            group=Call(sizes,"GetGroup",Enum.Parse(Type("GameViewSizeGroupType"),"Standalone"));
            var gameViewType = Type("GameView");
            var main = Type("PlayModeView").GetMethod("GetMainPlayModeView", Flags).Invoke(null, null) as EditorWindow;
            window = gameViewType.IsInstanceOfType(main) ? main : EditorWindow.GetWindow(gameViewType);
            selection=window.GetType().GetProperty("selectedSizeIndex",Flags);
            previous=(int)selection.GetValue(window);
        }
        public void Set(int width,int height)
        {
            int count=(int)Call(group,"GetTotalCount");int found=-1;
            for(int i=0;i<count;i++)
            {
                var size=Call(group,"GetGameViewSize",i);
                if((int)size.GetType().GetProperty("width",Flags).GetValue(size)==width &&
                   (int)size.GetType().GetProperty("height",Flags).GetValue(size)==height)
                {
                    found=i;
                    break;
                }
            }
            if(found<0)
            {
                var value=Activator.CreateInstance(Type("GameViewSize"),Flags,null,
                    new object[]{Enum.Parse(Type("GameViewSizeType"),"FixedResolution"),width,height,"UI Test "+width+"x"+height},null);
                Call(group,"AddCustomSize",value);added.Add(value);found=count;
            }
            selection.SetValue(window,found);window.Repaint();
        }
        /// <summary>Waits for normal Game view repaints and saves the existing display texture as a PNG.</summary>
        public IEnumerator Capture(string path)
        {
            path = Path.GetFullPath(path);
            window.Repaint();
            for (int frame = 0; frame < 3; frame++) yield return null;

            var field = Type("PlayModeView").GetField("m_TargetTexture", Flags);
            if (field == null) throw new MissingFieldException("UnityEditor.PlayModeView", "m_TargetTexture");
            var target = (RenderTexture)field.GetValue(window);
            if (target == null || !target.IsCreated() || target.width != Screen.width || target.height != Screen.height)
                throw new InvalidOperationException($"Game view target {target?.width}x{target?.height}, expected {Screen.width}x{Screen.height}: {path}");

            var previousTarget = RenderTexture.active;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            byte[] png;
            try
            {
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                if (SystemInfo.graphicsUVStartsAtTop)
                {
                    var pixels = image.GetRawTextureData<byte>();
                    int stride = image.width * 3; // RGB24, no mipmaps
                    using var row = new NativeArray<byte>(stride, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                    for (int y = 0; y < image.height / 2; y++)
                    {
                        int first = y * stride, last = (image.height - 1 - y) * stride;
                        NativeArray<byte>.Copy(pixels, first, row, 0, stride);
                        NativeArray<byte>.Copy(pixels, last, pixels, first, stride);
                        NativeArray<byte>.Copy(row, 0, pixels, last, stride);
                    }
                }
                png = image.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = previousTarget;
                UnityEngine.Object.DestroyImmediate(image);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(pending, png);
                if (File.Exists(path)) File.Replace(pending, path, null);
                else File.Move(pending, path);
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
        }

        public void Dispose()
        {
            selection.SetValue(window,previous);
            for(int i=(int)Call(group,"GetTotalCount")-1;i>=0;i--)
                if(added.Contains(Call(group,"GetGameViewSize",i)))
                    Call(group,"RemoveCustomSize",i);
            window.Repaint();
        }
    }
}
#endif
