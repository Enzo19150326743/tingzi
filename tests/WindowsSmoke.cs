// Run each unpacked EXE inside its own .NET Framework process. Load its real
// model and WPF controls without launching the tray, microphone or audio tap.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Expression = System.Linq.Expressions.Expression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class WindowsSmoke {
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool SetDllDirectory(string path);

    static void Check(bool value, string name) {
        if (!value) throw new InvalidOperationException(name);
        Console.WriteLine("PASS " + name);
    }

    static object Call(object obj, string name, params object[] args) {
        return obj.GetType().GetMethod(name, Members).Invoke(obj, args);
    }

    static void Recognize(Assembly assembly, string folder, string sample) {
        byte[] wav;
        using (var input = assembly.GetManifestResourceStream("Ting.sample.wav"))
        using (var buffer = new MemoryStream()) {
            input.CopyTo(buffer);
            wav = buffer.ToArray();
        }
        Check(File.ReadAllBytes(sample).SequenceEqual(wav), "embedded self-test WAV");
        int first = Encoding.ASCII.GetString(wav, 0, 128).IndexOf("data", StringComparison.Ordinal) + 8;
        var pcm = new float[BitConverter.ToInt32(wav, first - 4) / 2];
        for (int i = 0; i < pcm.Length; i++) pcm[i] = BitConverter.ToInt16(wav, first + i * 2) / 32768f;
        var type = assembly.GetType("Ting.Model", true);
        using (var model = (IDisposable)Activator.CreateInstance(type, new object[]{folder, 2})) {
            var phrase = Call(model, "Decode", pcm, 0.0);
            var text = (string)phrase.GetType().GetField("Raw", Members).GetValue(phrase);
            Check(Regex.Replace(text, @"[\s\p{P}]", "") == "请你做一个简单的自我介绍", "native ASR in packaged EXE");
        }
    }

    static void TwoStep(Assembly assembly) {
        // Reserve keys in memory. No RegisterHotKey, SendInput or real clipboard.
        var type = assembly.GetType("Ting.CopyKeys", true);
        var constructor = type.GetConstructors(Members).Single(c => c.GetParameters().Length == 4);
        var held = new HashSet<int>();
        Func<int,uint,bool> reserve = (id,key) => held.Add(id);
        Action<int> release = id => held.Remove(id);
        Type target = assembly.GetType("Ting.PasteTarget", true);
        var focus = Expression.Lambda(Expression.Default(target)).Compile();
        using (var keys = (IDisposable)constructor.Invoke(new object[]{reserve, release, focus, null})) {
            Check((bool)Call(keys,"Arm") && (bool)Call(keys,"Listen") && held.SetEquals(new[]{41,42}), "arm Ctrl+C and Ctrl+V");
            Call(keys,"BindCancel");
            Check(held.Contains(44), "Esc during capture");
            Call(keys,"UnbindCancel");
            var job = Activator.CreateInstance(assembly.GetType("Ting.Delivery", true), true);
            Check((bool)Call(job,"Request",keys) && !(bool)Call(job,"Request",keys), "single early paste request");
            Check((bool)Call(job,"Withdraw") && !(bool)Call(job,"Request",keys), "withdrawal survives repeated V");
            Call(keys,"Finish");
            Check(held.SetEquals(new[]{41}), "paste binding released");
            Call(keys,"Pause");
            Check(held.Count == 0, "pause releases copy binding");
        }
    }

    static IEnumerable<DependencyObject> Walk(DependencyObject node) {
        yield return node;
        for (int i=0; i<VisualTreeHelper.GetChildrenCount(node); i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(node,i))) yield return child;
    }

    static void Card(Assembly assembly, string stage, bool queued, bool copyOnly, string label) {
        var type = assembly.GetType("Ting.View", true);
        var view = Activator.CreateInstance(type);
        type.GetField("stage").SetValue(view, Enum.Parse(assembly.GetType("Ting.Stage",true),stage));
        foreach (var key in new[]{"two","pair","pauseKey","cancelKey"}) type.GetField(key).SetValue(view,true);
        type.GetField("queued").SetValue(view,queued);
        type.GetField("copyOnly").SetValue(view,copyOnly);
        type.GetField("text").SetValue(view,"测试转写结果");
        var root = (FrameworkElement)Call(view,"Build");
        root.Measure(new Size(500,300));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(360,160,96,96,PixelFormats.Pbgra32);
        bitmap.Render(root);
        var pixels = new int[360*160];
        bitmap.CopyPixels(pixels,360*4,0);
        Check(pixels.Any(p=>p!=0) && Walk(root).OfType<TextBlock>().Any(t=>t.Text.Contains(label)), "offscreen WPF " + stage + " / " + label);
        Check(Walk(root).OfType<FrameworkElement>().Any(e=>object.Equals(e.Tag,"copyOnly")) == queued, "withdraw control visibility");
    }

    [STAThread]
    static int Main(string[] args) {
        try {
            var path = Path.GetFullPath(args[0]);
            var folder = Path.GetDirectoryName(path);
            Check(IntPtr.Size == 8 && SetDllDirectory(folder), "x64 runtime directory");
            var app = Assembly.LoadFrom(path);
            Check(app.GetName().Version.ToString() == args[1] && FileVersionInfo.GetVersionInfo(path).FileVersion == args[1], "EXE version " + args[1]);
            Check(app.EntryPoint != null && app.GetName().ProcessorArchitecture == ProcessorArchitecture.Amd64, "x64 managed entry point");
            Recognize(app,folder,args[2]);
            TwoStep(app);
            var application = new Application();
            Card(app,"Idle",false,false,"开始收听");
            Card(app,"Listening",false,false,"停止并复制");
            Card(app,"Thinking",true,false,"改为只复制");
            Card(app,"Thinking",false,true,"已取消自动粘贴");
            Card(app,"Copied",false,false,"再次复制");
            application.Shutdown();
            Console.WriteLine("PACKAGE SMOKE PASS");
            return 0;
        } catch (Exception ex) {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
