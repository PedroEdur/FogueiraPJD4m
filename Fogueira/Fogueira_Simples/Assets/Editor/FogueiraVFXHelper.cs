using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

public static class FogueiraVFXHelper
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    static Assembly vfx;

    class Camada
    {
        public string nome, tex;
        public int cols, rows;
        public float rate, vidaA, vidaB, sizeA, sizeB, vel, spread, altura;
        public Color cor;
        public bool smoke;
        public Camada(string n, string t, int x, int y, float r, float a, float b, float s, float S, float v, float d, Color c, bool f, float h)
        { nome = n; tex = t; cols = x; rows = y; rate = r; vidaA = a; vidaB = b; sizeA = s; sizeB = S; vel = v; spread = d; cor = c; smoke = f; altura = h; }
    }

    public static void ConfigurarTexturas()
    {
        foreach (var path in Directory.GetFiles("Assets/Texturas", "*.png"))
        {
            var importer = AssetImporter.GetAtPath(path.Replace('\\', '/')) as TextureImporter;
            if (!importer) continue;
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
        }
    }

    public static List<VisualEffectAsset> GerarAssets(string pastaBase)
    {
        vfx = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Unity.VisualEffectGraph.Editor");
        var pasta = pastaBase + "/EfeitosFogueira";
        Directory.CreateDirectory(pasta);
        AssetDatabase.Refresh();

        var efeitos = new[] {
            new Camada("Chamas principais", "Flame03_16x4", 16, 4, 35, .78f, 1.32f, .27f, .52f, 1.14f, .20f, new Color(1.65f,.66f,.24f), false, .24f),
            new Camada("Chamas menores", "SmallFlame01_16x4", 16, 4, 17, .40f, .76f, .16f, .30f, .83f, .27f, new Color(1.42f,.42f,.12f), false, .17f),
            new Camada("Fumaca", "WispySmoke03b_8x8", 8, 8, 6, 2.4f, 3.4f, .28f, .55f, .61f, .14f, new Color(.35f,.34f,.33f), true, .82f),
            new Camada("Brasas", "Brasa", 1, 1, 15, .85f, 1.8f, .014f, .028f, 1.36f, .20f, new Color(2.20f,.77f,.16f), false, .22f)
        };

        var lista = new List<VisualEffectAsset>();
        foreach (var c in efeitos)
            {try{lista.Add(CriarGraph(c,pasta));}catch(Exception e){lista.Add(null);Debug.LogError("Fogueira: "+c.nome+" - "+e);}}
        return lista;
    }

    static IEnumerable<Type> Tipos(Assembly a) { try { return a.GetTypes(); } catch (ReflectionTypeLoadException e) { return e.Types.Where(t => t != null); } }
    static Type Tipo(string n) => Tipos(vfx).First(t => t.Name == n && typeof(ScriptableObject).IsAssignableFrom(t));
    static object Novo(string n) => ScriptableObject.CreateInstance(Tipo(n));
    static IEnumerable<MethodInfo> Metodos(Type t, string n) { for (; t != null; t = t.BaseType) foreach (var m in t.GetMethods(F)) if (m.Name == n) yield return m; }
    static object Invocar(object o, string n, params object[] args)
    {
        var t = o as Type ?? o.GetType();
        foreach (var m in Metodos(t, n))
        {
            if (m.ContainsGenericParameters || (o is Type && !m.IsStatic)) continue;
            var p = m.GetParameters(); if (p.Length < args.Length || p.Skip(args.Length).Any(x => !x.IsOptional)) continue;
            if (args.Where((a, i) => a != null && !p[i].ParameterType.IsInstanceOfType(a)).Any()) continue;
            var all = new object[p.Length]; Array.Copy(args, all, args.Length); for (int i = args.Length; i < p.Length; i++) all[i] = p[i].DefaultValue;
            return m.Invoke(o is Type ? null : o, all);
        }
        throw new MissingMethodException(t.FullName, n);
    }
    static PropertyInfo Prop(Type t, string n) { for (; t != null; t = t.BaseType) { var p = t.GetProperty(n, F); if (p != null) return p; } return null; }
    static FieldInfo Campo(Type t, string n) { for (; t != null; t = t.BaseType) { var p = t.GetField(n, F); if (p != null) return p; } return null; }
    static object Ler(object o, string n) { var p = Prop(o.GetType(), n); if (p != null) return p.GetValue(o); var f = Campo(o.GetType(), n); if (f != null) return f.GetValue(o); throw new MissingMemberException(o.GetType().Name, n); }
    static void Escrever(object o, string n, object value) { var p = Prop(o.GetType(), n); if (p != null && p.CanWrite) { p.SetValue(o, value); return; } var f = Campo(o.GetType(), n); if (f != null) { f.SetValue(o, value); return; } throw new MissingMemberException(o.GetType().Name, n); }
    static object Ext(string n, object arg)
    {
        foreach (var t in Tipos(vfx)) if (t.IsAbstract && t.IsSealed) foreach (var m in t.GetMethods(F))
        { var p = m.GetParameters(); if (m.Name == n && m.IsStatic && !m.ContainsGenericParameters && p.Length == 1 && p[0].ParameterType.IsInstanceOfType(arg)) return m.Invoke(null, new[] { arg }); }
        throw new MissingMethodException(n);
    }
    static void Setting(object o, string n, object val)
    {
        if (val is string s)
        {
            var f = Campo(o.GetType(), n);
            if (f != null && f.FieldType.IsEnum) val = Enum.Parse(f.FieldType, s, true);
            else if (f == null)
            {
                try { var cur = Ler(Invocar(o, "GetSetting", n), "value"); if (cur != null && cur.GetType().IsEnum) val = Enum.Parse(cur.GetType(), s, true); } catch { }
            }
        }
        Invocar(o, "SetSettingValue", n, val);
    }
    static bool Try(Action f) { try { f(); return true; } catch { return false; } }
    static void Add(object parent, object child) => Invocar(parent, "AddChild", child);
    static object Slot(object o, int i) => Invocar(o, "GetInputSlot", i);
    static object SlotNome(object o, string n) => ((IEnumerable)Ler(o, "inputSlots")).Cast<object>().First(s => string.Equals((string)Ler(s, "name"), n, StringComparison.OrdinalIgnoreCase));
    static object Converter(object value, Type t)
    {
        if (value == null || t.IsInstanceOfType(value)) return value;
        foreach (var m in t.GetMethods(F).Concat(value.GetType().GetMethods(F))) if (m.IsStatic && (m.Name == "op_Implicit" || m.Name == "op_Explicit") && m.ReturnType == t && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.IsInstanceOfType(value)) return m.Invoke(null, new[] { value });
        if (value is Vector3 rgb && t == typeof(Color)) return new Color(rgb.x, rgb.y, rgb.z, 1);
        if (value is Vector3 v)
        {
            var r = Activator.CreateInstance(t);
            var field = t.GetFields(F).FirstOrDefault(f => f.FieldType == typeof(Vector3));
            if (field != null) { field.SetValue(r, v); return r; }
        }
        return Convert.ChangeType(value, t);
    }
    static void Valor(object slot, object val) { var atual = Ler(slot, "value"); if (atual != null && !(atual is Object)) val = Converter(val, atual.GetType()); Escrever(slot, "value", val); }
    static void Attr(object context, string attr, object a, object b = null, string random = "Uniform")
    { var block = Novo("SetAttribute"); Setting(block, "attribute", attr); if (b != null) Setting(block, "Random", random); Add(context, block); Valor(Slot(block, 0), a); if (b != null) Valor(Slot(block, 1), b); }
    static void Curva(object context, string attr, AnimationCurve curve, string composition = "Overwrite")
    { var b = Novo("AttributeFromCurve"); Setting(b, "attribute", attr); Setting(b, "Composition", composition); Add(context, b); Valor(Slot(b, 0), curve); }
    static void Contexto(object graph, object c, string label, float y) { Escrever(c, "label", label); Escrever(c, "position", new Vector2(0, y)); Add(graph, c); }

    static VisualEffectAsset CriarGraph(Camada c, string pasta)
    {
        string path = pasta + "/" + c.nome.Replace(" ", "_") + ".vfx";
        if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
        const string templates = "Packages/com.unity.visualeffectgraph/Editor/Templates/";
        string template = templates + "02_Simple_Loop.vfx";
        if (!AssetDatabase.CopyAsset(template, path))
        {
            var pkg = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.visualeffectgraph");
            var dir = pkg == null ? null : Path.Combine(pkg.resolvedPath, "Editor/Templates");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) throw new Exception("Templates VFX nao encontrados.");
            var files = Directory.GetFiles(dir, "*.vfx", SearchOption.AllDirectories);
            var source = files.FirstOrDefault(f => Path.GetFileName(f).IndexOf("Simple_Loop", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? files.FirstOrDefault(f => Path.GetFileName(f).IndexOf("loop", StringComparison.OrdinalIgnoreCase) >= 0) ?? files.FirstOrDefault();
            if (source == null) throw new Exception("Template VFX nao encontrado.");
            File.Copy(source, path, true);
        }
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var asset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(path); if (!asset) throw new Exception("Asset VFX nao importou.");
        var resource = Ext("GetResource", asset);
        object graph;
        try { graph = Ext("GetOrCreateGraph", resource); }
        catch (MissingMethodException) { graph = Ext("GetGraph", resource); }
        Invocar(graph, "RemoveAllChildren");
        var spawn = Novo("VFXBasicSpawner"); var init = Novo("VFXBasicInitialize"); var update = Novo("VFXBasicUpdate"); var output = Novo("VFXPlanarPrimitiveOutput");
        Contexto(graph, spawn, c.nome + " - Emissao", 0); Contexto(graph, init, "Nascimento", 300); Contexto(graph, update, "Movimento", 1080); Contexto(graph, output, "Aparencia", 1470);
        Invocar(spawn, "LinkTo", init); Invocar(init, "LinkTo", update); Invocar(update, "LinkTo", output);
        var rate = Novo("VFXSpawnerConstantRate"); Add(spawn, rate); Valor(Slot(rate, 0), c.rate);
        Setting(init, "capacity", 512u);
        if (!Try(() => { Setting(init, "boundsMode", "Manual"); var sl = SlotNome(init, "bounds"); var v = Ler(sl, "value"); Escrever(v, "center", new Vector3(0, 2.2f, 0)); Escrever(v, "size", new Vector3(10, 10, 10)); Valor(sl, v); }))
        {
            Try(() => Setting(init, "boundsMode", "Automatic"));
        }
        Attr(init, "position", new Vector3(-c.spread, 0, -c.spread), new Vector3(c.spread, .12f, c.spread), "PerComponent");
        Attr(init, "velocity", new Vector3(c.smoke ? .03f : -.22f, c.vel * .65f, -.20f), new Vector3(c.smoke ? .48f : .30f, c.vel * 1.35f, .20f), "PerComponent");
        Attr(init, "lifetime", c.vidaA, c.vidaB); Attr(init, "size", c.sizeA, c.sizeB);
        Attr(init, "color", new Vector3(c.cor.r, c.cor.g, c.cor.b));
        if (c.cols > 1) Try(() => { Attr(init, "scale", new Vector3(1, 1.65f, 1)); });
        Try(() => { var g = Novo("Gravity"); Add(update, g); Valor(Slot(g, 0), new Vector3(c.smoke ? .06f : 0, c.smoke ? .10f : .23f, 0)); });
        Setting(output, "blendMode", c.smoke ? "Alpha" : "Additive");
        Try(() => { var o = Novo("Orient"); Add(output, o); });
        bool atlas = c.cols > 1;
        if (atlas)
        {
            atlas = Try(() =>
            {
                Setting(output, "uvMode", "Flipbook"); Try(() => Setting(output, "flipbookBlendFrames", false));
                var slot = SlotNome(output, "flipBookSize"); var old = Ler(slot, "value");
                if (old is Vector2) Valor(slot, new Vector2(c.cols, c.rows));
                else { Escrever(old, "x", Convert.ChangeType(c.cols, Ler(old, "x").GetType())); Escrever(old, "y", Convert.ChangeType(c.rows, Ler(old, "y").GetType())); Valor(slot, old); }
                Curva(output, "texIndex", AnimationCurve.Linear(0, 0, 1, c.cols * c.rows - 1.01f));
            });
            if (!atlas) Setting(output, "uvMode", "Default");
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Texturas/" + c.tex + (c.cols > 1 && !atlas ? "_frame" : "") + ".png");
        if (!tex) throw new Exception("Textura nao encontrada: " + c.tex);
        Valor(SlotNome(output, "mainTexture"), tex);
        Try(() => Curva(output, "alpha", c.smoke ? new AnimationCurve(new Keyframe(0, 0), new Keyframe(.22f, .23f), new Keyframe(.65f, .15f), new Keyframe(1, 0)) : new AnimationCurve(new Keyframe(0, 0), new Keyframe(.14f, .85f), new Keyframe(.48f, .75f), new Keyframe(1, 0))));
        Try(() => Curva(output, "size", c.smoke ? new AnimationCurve(new Keyframe(0, .65f), new Keyframe(.4f, 1.15f), new Keyframe(1, 2.2f)) : new AnimationCurve(new Keyframe(0, .6f), new Keyframe(.30f, 1.1f), new Keyframe(.75f, .85f), new Keyframe(1, .4f)), "Multiply"));
        EditorUtility.SetDirty((Object)graph); EditorUtility.SetDirty((Object)resource);
        Ext("WriteAssetWithSubAssets", resource);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        return AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(path);
    }
}
