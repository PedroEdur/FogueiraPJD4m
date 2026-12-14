using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class MontarFogueira
{
    const string Pasta = "Assets/FogueiraGerada";
    const string Cena = Pasta + "/Fogueira.unity";
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    static MontarFogueira() { EditorApplication.delayCall += Inicio; }
    static void Inicio()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += Inicio; return; }
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (File.Exists(Cena))
        {
            var atual = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(atual.path) && !atual.isDirty) EditorSceneManager.OpenScene(Cena);
            return;
        }
        if (SessionState.GetBool("FogueiraSimplesTentativa", false) || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty) return;
        SessionState.SetBool("FogueiraSimplesTentativa", true);
        Montar();
    }
    [MenuItem("Fogueira/Abrir cena")]
    static void Abrir() { if (File.Exists(Cena)) { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(Cena); } else Montar(); }
    [MenuItem("Fogueira/Montar projeto")]
    public static void Montar()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (File.Exists(Cena)) { Abrir(); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        try
        {
            Directory.CreateDirectory(Pasta); AssetDatabase.Refresh();
            ConfigurarURP();
            FogueiraVFXHelper.ConfigurarTexturas();
            var cena = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var raiz = new GameObject("Fogueira - Visual Effect Graph");
            Ambiente();
            var erros = GerarCamadas(raiz);
            AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(cena, Cena);
            EditorBuildSettings.scenes = new[]{new EditorBuildSettingsScene(Cena,true)};
            Selection.activeGameObject = raiz;
            if (erros.Count>0) EditorUtility.DisplayDialog("Fogueira", "A cena foi salva, mas "+erros.Count+" grafos precisam de correcao. Veja Console e LEIA-ME.", "OK");
            else Debug.Log("Fogueira: quatro Visual Effect Graphs gerados. Abra Game e pressione Play.");
        }
        catch(Exception e) { Debug.LogError("Fogueira: falha de montagem.\n"+e); }
    }
    [MenuItem("Fogueira/Corrigir efeitos")]
    static void CorrigirEfeitos()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!File.Exists(Cena)) { Montar(); return; }
        try
        {
            var cena = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (cena.path != Cena)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                cena = EditorSceneManager.OpenScene(Cena);
            }
            var raiz = GameObject.Find("Fogueira - Visual Effect Graph");
            if (!raiz) raiz = new GameObject("Fogueira - Visual Effect Graph");
            FogueiraVFXHelper.ConfigurarTexturas();
            var nomes = new HashSet<string>{"Chamas principais", "Chamas menores", "Fumaca", "Brasas"};
            for (int i=raiz.transform.childCount-1;i>=0;i--)
            {
                var filho=raiz.transform.GetChild(i);
                if(nomes.Contains(filho.name)) Object.DestroyImmediate(filho.gameObject);
            }
            var erros=GerarCamadas(raiz);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(cena);
            EditorSceneManager.SaveScene(cena);
            Selection.activeGameObject=raiz;
            if(erros.Count>0) EditorUtility.DisplayDialog("Fogueira", erros.Count+" grafos ainda precisam de correcao. Veja o Console.", "OK");
            else EditorUtility.DisplayDialog("Fogueira", "Os quatro grafos foram gerados. Pressione Play para testar.", "OK");
        }
        catch(Exception e) { Debug.LogError("Fogueira: "+e.GetBaseException()+"\n"+e); }
    }
    static List<string> GerarCamadas(GameObject raiz)
    {
        var assets = FogueiraVFXHelper.GerarAssets(Pasta);
        string[] nomes = { "Chamas principais", "Chamas menores", "Fumaca", "Brasas" };
        float[] alturas = { .24f, .17f, .82f, .22f };
        var erros = new List<string>();
        for (int i = 0; i < nomes.Length; i++)
        {
            if (i >= assets.Count || !assets[i]) { erros.Add(nomes[i]); continue; }
            var o = new GameObject(nomes[i]);
            o.transform.SetParent(raiz.transform, false);
            o.transform.localPosition = Vector3.up * alturas[i];
            o.AddComponent<VisualEffect>().visualEffectAsset = assets[i];
        }
        return erros;
    }
    static void ConfigurarURP()
    {
        PlayerSettings.colorSpace = ColorSpace.Linear;
        var rend = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Pasta+"/Renderer.asset");
        if (!rend)
        {
            var method=typeof(UniversalRenderPipelineAsset).GetMethods(F).FirstOrDefault(m=>m.IsStatic&&m.Name=="CreateRendererAsset"&&m.GetParameters().Length==4);
            if(method!=null){var p=method.GetParameters();rend=(UniversalRendererData)method.Invoke(null,new object[]{Pasta+"/Renderer.asset",Enum.Parse(p[1].ParameterType,"UniversalRenderer"),false,"Renderer"});}
            else {rend=ScriptableObject.CreateInstance<UniversalRendererData>();AssetDatabase.CreateAsset(rend,Pasta+"/Renderer.asset");}
        }
        var pipe = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Pasta+"/URP.asset");
        if (!pipe)
        {
            var create = typeof(UniversalRenderPipelineAsset).GetMethods(F).FirstOrDefault(m=>m.IsStatic && m.Name=="Create" && m.GetParameters().Length==1 && m.GetParameters()[0].ParameterType.IsAssignableFrom(typeof(UniversalRendererData)));
            pipe = create!=null ? (UniversalRenderPipelineAsset)create.Invoke(null,new object[]{rend}) : ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
            AssetDatabase.CreateAsset(pipe,Pasta+"/URP.asset");
        }
        var so = new SerializedObject(pipe); var list=so.FindProperty("m_RendererDataList");
        if(list!=null){list.arraySize=1;list.GetArrayElementAtIndex(0).objectReferenceValue=rend;}
        var idx=so.FindProperty("m_DefaultRendererIndex"); if(idx!=null)idx.intValue=0;
        var hdr=so.FindProperty("m_SupportsHDR"); if(hdr!=null)hdr.boolValue=true;
        so.ApplyModifiedPropertiesWithoutUndo();
        GraphicsSettings.defaultRenderPipeline=pipe; QualitySettings.renderPipeline=pipe; EditorUtility.SetDirty(pipe); AssetDatabase.SaveAssets();
    }
    static Material Mat(string nome,Color cor,float smooth=.1f){var p=Pasta+"/"+nome+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(p);if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,p);}m.SetColor("_BaseColor",cor);m.SetFloat("_Smoothness",smooth);EditorUtility.SetDirty(m);return m;}
    static GameObject Forma(PrimitiveType t,string name,Vector3 pos,Vector3 scale,Quaternion rot,Material mat,Transform parent){var o=GameObject.CreatePrimitive(t);o.name=name;o.transform.SetParent(parent,false);o.transform.position=pos;o.transform.localScale=scale;o.transform.rotation=rot;o.GetComponent<Renderer>().sharedMaterial=mat;var col=o.GetComponent<Collider>();if(col)Object.DestroyImmediate(col);return o;}
    static void Ambiente()
    {
        // Uma pequena fogueira sobre terra, sem acampamento ou decoracao externa.
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.30f,.29f,.27f);
        RenderSettings.fog = false;
        var cam = new GameObject("Main Camera").AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.gameObject.AddComponent<AudioListener>();
        cam.transform.position = new Vector3(2.5f,2.6f,-4.4f);
        cam.transform.LookAt(new Vector3(0,1.20f,0));
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(.15f,.14f,.13f);
        cam.fieldOfView = 44f; cam.allowHDR = true;
        cam.nearClipPlane = .05f; cam.farClipPlane = 60f;
        var root = new GameObject("Cenario").transform;
        var terra = Mat("Terra seca",new Color(.24f,.18f,.13f),.03f);
        var cinza = Mat("Cinzas",new Color(.065f,.05f,.043f),.02f);
        var casca = Mat("Casca da lenha",new Color(.16f,.082f,.037f),.07f);
        var ponta = Mat("Madeira cortada",new Color(.41f,.25f,.13f),.06f);
        var pedra = Mat("Pedra clara",new Color(.38f,.35f,.30f),.06f);
        var pedra2 = Mat("Pedra escura",new Color(.27f,.26f,.24f),.05f);
        var carvao = Mat("Carvao",new Color(.045f,.035f,.027f),.02f);
        Forma(PrimitiveType.Plane,"Solo",new Vector3(0,-.025f,0),new Vector3(5,1,5),Quaternion.identity,terra,root);
        Forma(PrimitiveType.Cylinder,"Leito de cinzas",new Vector3(0,-.012f,0),new Vector3(1.36f,.025f,1.15f),Quaternion.Euler(0,14,0),cinza,root);
        var rng = new System.Random(5921);
        float U() => (float)rng.NextDouble();
        // Sete pedras espaçadas, sem circulo perfeito.
        float[] angulos = { 8f, 58f, 110f, 170f, 222f, 272f, 321f };
        for(int i=0;i<angulos.Length;i++)
        {
            float a=angulos[i]*Mathf.Deg2Rad, r=.77f+.07f*U();
            Forma(PrimitiveType.Sphere,"Pedra "+(i+1),new Vector3(Mathf.Cos(a)*r,.095f,Mathf.Sin(a)*r),new Vector3(.42f+.10f*U(),.23f+.08f*U(),.32f+.10f*U()),Quaternion.Euler(9+i*5,35+i*41,7-i*3),i%3==0?pedra2:pedra,root);
        }
        // Lenhas radiais, apoiadas nas extremidades e inclinadas em direcao ao fogo.
        for(int i=0;i<5;i++)
        {
            float a=(i*72f+18f+7f*U())*Mathf.Deg2Rad;
            var dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
            var baixo=dir*(.63f+.03f*U())+Vector3.up*.12f;
            var alto=dir*.07f+Vector3.up*(.46f+.08f*U());
            var eixo=alto-baixo; float meio=eixo.magnitude*.5f;
            var centro=(alto+baixo)*.5f;
            var q=Quaternion.FromToRotation(Vector3.up,eixo.normalized);
            float diametro=.20f+.04f*U();
            Forma(PrimitiveType.Cylinder,"Lenha radial "+(i+1),centro,new Vector3(diametro,meio,diametro),q,casca,root);
            foreach(float sinal in new[]{-1f,1f})
                Forma(PrimitiveType.Cylinder,"Corte da lenha",centro+eixo.normalized*sinal*(meio+.003f),new Vector3(diametro*.84f,.006f,diametro*.84f),q,ponta,root);
        }
        for(int i=0;i<8;i++)
        {
            float a=U()*Mathf.PI*2,r=.12f+.36f*U();
            Forma(PrimitiveType.Sphere,"Carvao "+(i+1),new Vector3(Mathf.Cos(a)*r,.035f,Mathf.Sin(a)*r),new Vector3(.13f+.08f*U(),.09f,.11f+.05f*U()),Quaternion.Euler(i*17,i*23,i*9),carvao,root);
        }
        var luz=new GameObject("Luz da fogueira").AddComponent<Light>();
        luz.transform.position=new Vector3(0,.82f,0); luz.type=LightType.Point;
        luz.color=new Color(1,.49f,.19f); luz.intensity=3.2f; luz.range=4.4f; luz.shadows=LightShadows.Soft;
        var sol=new GameObject("Luz suave").AddComponent<Light>();
        sol.type=LightType.Directional; sol.color=new Color(1,.88f,.72f); sol.intensity=.72f;
        sol.shadows=LightShadows.Soft; sol.transform.rotation=Quaternion.Euler(35,-35,0);
        var volume=new GameObject("Bloom").AddComponent<Volume>(); volume.isGlobal=true;
        var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(Pasta+"/PosProcessamento.asset");
        if(!profile)
        {
            profile=ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile,Pasta+"/PosProcessamento.asset");
            var b=profile.Add<Bloom>(true); b.threshold.Override(.92f); b.intensity.Override(.20f); b.scatter.Override(.60f);
            AssetDatabase.AddObjectToAsset(b,profile); EditorUtility.SetDirty(profile);
        }
        volume.sharedProfile=profile; cam.GetUniversalAdditionalCameraData().renderPostProcessing=true;
    }
}
