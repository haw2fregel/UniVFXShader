using UnityEngine;
using System.Collections.Generic;
using UnityEditor;
using System;
using System.Globalization;
using System.IO;


namespace UniVFX.Editor
{
    public class UniVFXCutoutInspector : ShaderGUI
    {
        ParticleSystem _ps;
        bool _viewVertexData = false;
        static RefactOption _refactOption = (RefactOption)Enum.ToObject(typeof(RefactOption), -1);
        List<UniVFXOption> _options;
        Gradient _heatGradation;
        // MARK: HeatGradation
        // 描画負荷ゲージで使うグラデーションの生成
        Gradient HeatGradation()
        {
            if (_heatGradation != null)
            {
                return _heatGradation;
            }

            _heatGradation = new Gradient();

            var colorKey = new GradientColorKey[4];
            colorKey[0].color = new Color(0, 0.608357f, 1);
            colorKey[0].time = 0.4f;
            colorKey[1].color = new Color(0.7f, 0.7f, 0.0f);
            colorKey[1].time = 0.42f;
            colorKey[2].color = new Color(1f, 0.5f, 0.0f);
            colorKey[2].time = 0.55f;
            colorKey[3].color = new Color(1f, 0f, 0);
            colorKey[3].time = 0.7f;

            var alphaKey = new GradientAlphaKey[1];
            alphaKey[0].alpha = 0.7f;
            alphaKey[0].time = 0.0f;

            _heatGradation.SetKeys(colorKey, alphaKey);

            return _heatGradation;
        }

        // MARK: AssignNewShaderToMaterial
        public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
        {
            material.shader = newShader;
            if(material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"))
            {
                material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
        }

        // MARK: OnGUI
        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            Material material = materialEditor.target as Material;
            if (material == null)
            {
                return;
            }
            Undo.RecordObject(material, "UniVFX Change");

            // MARK: Setup
            if (_options == null)
            {
                _options = new List<UniVFXOption>();
                _options.Add(new MainTexture(isCanvas: false, isBRP: false));
                _options.Add(new MaskTexture(isCanvas: false, isBRP: false));
                _options.Add(new BlendTexture(isCanvas: false, isBRP: false));
                _options.Add(new GradationColor(isCanvas: false, isBRP: false));
                _options.Add(new Dissolve(isCanvas: false, isBRP: false));
                _options.Add(new UVDistortion(isCanvas: false, isBRP: false));
                _options.Add(new UVBend(isCanvas: false, isBRP: false));
                _options.Add(new UVParallax(isCanvas: false, isBRP: false));
                _options.Add(new UVRotate(isCanvas: false, isBRP: false));
                _options.Add(new UVFripBook(isCanvas: false, isBRP: false));
                _options.Add(new HSVShift(isCanvas: false, isBRP: false));
                _options.Add(new SurfaceFade(isCanvas: false, isBRP: false));
                _options.Add(new FakeLight(isCanvas: false, isBRP: false));
                _options.Add(new VertexAnimation(isCanvas: false, isBRP: false));
                _options.Add(new FaceColor(isCanvas: false, isBRP: false));
                _options.Add(new Time(isCanvas: false, isBRP: false));
                _options.Add(new SurfaceOptionCutout(isCanvas: false, isBRP: false));
            }
            foreach (var option in _options)
            {
                option.SetMaterial(material);
            }
            var useVertexDataList = new List<List<string>>();
            for (int i = 0; i < Enum.GetValues(typeof(VertexData)).Length; i++)
            {
                useVertexDataList.Add(new List<string>());
                useVertexDataList[i].Add(((VertexData)Enum.ToObject(typeof(VertexData), i)).ToString());
            }
            var useVertexColorDataList = new List<List<string>>();
            for (int i = 0; i < Enum.GetValues(typeof(VertexColorData)).Length; i++)
            {
                useVertexColorDataList.Add(new List<string>());
                useVertexColorDataList[i].Add(((VertexColorData)Enum.ToObject(typeof(VertexColorData), i)).ToString());
            }


            // MARK: ViewOptions
            foreach (var option in _options)
            {
                //Shader変更時の不正データを修正
                option.VaridateCustomData();
                //Inspector表示
                EditorGUI.BeginChangeCheck();
                option.OptionGUI();
                if (EditorGUI.EndChangeCheck())
                {
                    EditorUtility.SetDirty(material);
                }
                //CustomDataの使用状況を収集
                option.CollectCustomData(ref useVertexDataList);
                option.CollectCustomColorData(ref useVertexColorDataList);
                EditorGUILayout.Space(0.5f);
            }

            EditorGUILayout.Space(2);
            GUI.color = new Color(5f, 5f, 5f, 1.0f);
            GUILayout.Box("", GUILayout.ExpandWidth(true), GUILayout.Height(4));
            using (new EditorGUI.IndentLevelScope())
            {
                // MARK: HeatGage
                // Optionの使用状況から描画負荷を判別。ゲージで表示
                var rect = EditorGUILayout.GetControlRect();
                EditorGUI.DrawRect(rect, new Color(0, 0, 0, 0.5f));
                int heat = 0;
                int heatMax = 0;
                foreach (var option in _options)
                {
                    option.GetHeatValue(ref heat, ref heatMax);
                }
                var heatRate = (float)heat / (float)heatMax;
                var heatRect = rect;
                heatRect.width *= heatRate;
                var heatColor = HeatGradation().Evaluate(heatRate);
                EditorGUI.DrawRect(heatRect, heatColor);
                EditorGUI.LabelField(rect, "Heat", EditorStyles.boldLabel);

                // MARK: ViewCustomData
                // CustomDataの使用状況を表示
                GUI.color = new Color(0.6f, 0.6f, 0.6f, 1.0f);
                _viewVertexData = EditorGUILayout.Foldout(_viewVertexData, "Use VertexData List");
                if (_viewVertexData)
                {
                    using (new EditorGUI.IndentLevelScope())
                    {
                        using (new EditorGUILayout.VerticalScope("Box"))
                        {
                            for (int i = 1; i < Enum.GetValues(typeof(VertexData)).Length; i++)
                            {
                                if (useVertexDataList[i].Count > 1)
                                {
                                    EditorGUILayout.LabelField("Float Data", EditorStyles.wordWrappedLabel);
                                    break;
                                }
                            }

                            using (new EditorGUI.IndentLevelScope(2))
                            {
                                for (int i = 1; i < Enum.GetValues(typeof(VertexData)).Length; i++)
                                {
                                    if (useVertexDataList[i].Count > 1)
                                    {
                                        EditorGUILayout.LabelField(((VertexData)Enum.ToObject(typeof(VertexData), i)).ToString() + ":", String.Join(" / ", useVertexDataList[i].GetRange(1, useVertexDataList[i].Count - 1)), EditorStyles.wordWrappedLabel);
                                    }
                                }
                            }

                            for (int i = 1; i < Enum.GetValues(typeof(VertexColorData)).Length; i++)
                            {
                                if (useVertexColorDataList[i].Count > 1)
                                {
                                    EditorGUILayout.LabelField("Color Data", EditorStyles.wordWrappedLabel);
                                    break;
                                }
                            }

                            using (new EditorGUI.IndentLevelScope(2))
                            {
                                for (int i = 1; i < Enum.GetValues(typeof(VertexColorData)).Length; i++)
                                {
                                    if (useVertexColorDataList[i].Count > 1)
                                    {
                                        EditorGUILayout.LabelField(((VertexColorData)Enum.ToObject(typeof(VertexColorData), i)).ToString() + ":", String.Join(" / ", useVertexColorDataList[i].GetRange(1, useVertexColorDataList[i].Count - 1)), EditorStyles.wordWrappedLabel);
                                    }
                                }
                            }
                        }
                    }
                }
                GUI.color = new Color(1f, 1f, 1f, 1.0f);
                if (_ps != null)
                {
                    if (GUILayout.Button("Set CustomData Label"))
                    {
                        SetCustomDataLabel(useVertexDataList, useVertexColorDataList);
                    }
                }

                GUILayout.Space(5);
                EditorGUILayout.LabelField("最適化", EditorStyles.boldLabel);
                _refactOption = (RefactOption)EditorGUILayout.EnumFlagsField("最適化設定", _refactOption);
                UniVFXUniqueShaderPathUtility.DrawOutputDirectoryField(material);
                if (GUILayout.Button("専用シェーダーに変換"))
                {
                    ConvertUniqueShader(materialEditor);
                }
            }
        }

        /// <summary>
        /// Materialの設定状況に応じて、ParticleSystemのCustomDataを設定する
        /// </summary>
        /// <param name="useVertexDataList"></param>
        /// <param name="useVertexColorDataList"></param>
        void SetCustomDataLabel(List<List<string>> useVertexDataList, List<List<string>> useVertexColorDataList)
        {
            var particleSystemSo = new SerializedObject(_ps);

            foreach (var item in useVertexDataList)
            {
                item.RemoveAt(0);
            }
            foreach (var item in useVertexColorDataList)
            {
                item.RemoveAt(0);
            }

            var isUseCustomVertex0 = useVertexDataList[(int)VertexData.TEXCOORD1X].Count + useVertexDataList[(int)VertexData.TEXCOORD1Y].Count + useVertexDataList[(int)VertexData.TEXCOORD1Z].Count + useVertexDataList[(int)VertexData.TEXCOORD1W].Count > 0;
            var isUseCustomColor0 = useVertexColorDataList[(int)VertexColorData.TEXCOORD1].Count > 0;
            var isUseCustomVertex1 = useVertexDataList[(int)VertexData.TEXCOORD2X].Count + useVertexDataList[(int)VertexData.TEXCOORD2Y].Count + useVertexDataList[(int)VertexData.TEXCOORD2Z].Count + useVertexDataList[(int)VertexData.TEXCOORD2W].Count > 0;
            var isUseCustomColor1 = useVertexColorDataList[(int)VertexColorData.TEXCOORD2].Count > 0;

            if (isUseCustomVertex0 || isUseCustomVertex1 || isUseCustomColor0 || isUseCustomColor1)
            {
                particleSystemSo.FindProperty("CustomDataModule.enabled").boolValue = true;
            }
            else
            {
                particleSystemSo.FindProperty("CustomDataModule.enabled").boolValue = false;
            }

            if (isUseCustomVertex0)
            {
                particleSystemSo.FindProperty("CustomDataModule.mode0").intValue = 1;

                if (useVertexDataList[(int)VertexData.TEXCOORD1X].Count > 0)
                {
                    particleSystemSo.FindProperty("CustomDataModule.vectorComponentCount0").intValue = 1;
                }
                if (useVertexDataList[(int)VertexData.TEXCOORD1Y].Count > 0)
                {
                    particleSystemSo.FindProperty("CustomDataModule.vectorComponentCount0").intValue = 2;
                }
                if (useVertexDataList[(int)VertexData.TEXCOORD1Z].Count > 0)
                {
                    particleSystemSo.FindProperty("CustomDataModule.vectorComponentCount0").intValue = 3;
                }
                if (useVertexDataList[(int)VertexData.TEXCOORD1W].Count > 0)
                {
                    particleSystemSo.FindProperty("CustomDataModule.vectorComponentCount0").intValue = 4;
                }
            }
            else
            {
                particleSystemSo.FindProperty("CustomDataModule.mode0").intValue = 0;
            }
            if (isUseCustomColor0)
            {
                particleSystemSo.FindProperty("CustomDataModule.mode0").intValue = 2;
            }

            if (isUseCustomVertex1)
            {
                particleSystemSo.FindProperty("CustomDataModule.mode1").intValue = 1;

                if (useVertexDataList[(int)VertexData.TEXCOORD2X].Count > 0)
                {
                    particleSystemSo.FindProperty("CustomDataModule.vectorComponentCount1").intValue = 1;
                }
                if (useVertexDataList[(int)VertexData.TEXCOORD2Y].Count > 0)
                {
                    particleSystemSo.FindProperty("CustomDataModule.vectorComponentCount1").intValue = 2;
                }
                if (useVertexDataList[(int)VertexData.TEXCOORD2Z].Count > 0)
                {
                    particleSystemSo.FindProperty("CustomDataModule.vectorComponentCount1").intValue = 3;
                }
                if (useVertexDataList[(int)VertexData.TEXCOORD2W].Count > 0)
                {
                    particleSystemSo.FindProperty("CustomDataModule.vectorComponentCount1").intValue = 4;
                }
            }
            else
            {
                particleSystemSo.FindProperty("CustomDataModule.mode1").intValue = 0;
            }
            if (isUseCustomColor1)
            {
                particleSystemSo.FindProperty("CustomDataModule.mode1").intValue = 2;
            }

            particleSystemSo.FindProperty("CustomDataModule.vectorLabel0_0").stringValue = string.Join("/", useVertexDataList[(int)VertexData.TEXCOORD1X]);
            particleSystemSo.FindProperty("CustomDataModule.vectorLabel0_1").stringValue = string.Join("/", useVertexDataList[(int)VertexData.TEXCOORD1Y]);
            particleSystemSo.FindProperty("CustomDataModule.vectorLabel0_2").stringValue = string.Join("/", useVertexDataList[(int)VertexData.TEXCOORD1Z]);
            particleSystemSo.FindProperty("CustomDataModule.vectorLabel0_3").stringValue = string.Join("/", useVertexDataList[(int)VertexData.TEXCOORD1W]);
            particleSystemSo.FindProperty("CustomDataModule.vectorLabel1_0").stringValue = string.Join("/", useVertexDataList[(int)VertexData.TEXCOORD2X]);
            particleSystemSo.FindProperty("CustomDataModule.vectorLabel1_1").stringValue = string.Join("/", useVertexDataList[(int)VertexData.TEXCOORD2Y]);
            particleSystemSo.FindProperty("CustomDataModule.vectorLabel1_2").stringValue = string.Join("/", useVertexDataList[(int)VertexData.TEXCOORD2Z]);
            particleSystemSo.FindProperty("CustomDataModule.vectorLabel1_3").stringValue = string.Join("/", useVertexDataList[(int)VertexData.TEXCOORD2W]);

            particleSystemSo.FindProperty("CustomDataModule.colorLabel0").stringValue = string.Join("/", useVertexColorDataList[(int)VertexColorData.TEXCOORD1]);
            particleSystemSo.FindProperty("CustomDataModule.colorLabel1").stringValue = string.Join("/", useVertexColorDataList[(int)VertexColorData.TEXCOORD2]);

            particleSystemSo.ApplyModifiedProperties();

        }

        override public void OnMaterialPreviewGUI(MaterialEditor materialEditor, Rect r, GUIStyle background)
        {
            _ps = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<ParticleSystem>() : null;
             materialEditor.DefaultPreviewGUI(r, background);
        }

        override public void OnMaterialInteractivePreviewGUI(MaterialEditor materialEditor, Rect r, GUIStyle background)
        {
            _ps = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<ParticleSystem>() : null;
            materialEditor.DefaultPreviewGUI(r, background);
        }

        public void ConvertUniqueShader(MaterialEditor materialEditor)
        {
            Material material = materialEditor.target as Material;
            if (material == null)
            {
                return;
            }
            var path = UniVFXUniqueShaderPathUtility.ResolveOutputPath(material, "Cutout");
            var dir = System.IO.Path.GetDirectoryName(path);

            var useVertexDataList = new List<List<string>>();
            for (int i = 0; i < Enum.GetValues(typeof(VertexData)).Length; i++)
            {
                useVertexDataList.Add(new List<string>());
            }
            foreach (var option in _options)
            {
                option.CollectCustomData(ref useVertexDataList);
            }
            
            var useUVChannelList = new List<List<string>>();
            for (int i = 0; i < UniVFXGUILayout._UVChannelOption.Length; i++)
            {
                useUVChannelList.Add(new List<string>());
            }
            foreach (var option in _options)
            {
                option.CollectUVChannel(ref useUVChannelList);
            }

            

            var shaderCode = "";
            shaderCode += "Shader \"UniVFX/" + UniVFXUniqueShaderPathUtility.SanitizeShaderName(System.IO.Path.GetFileNameWithoutExtension(path)) + "\"\n";
            shaderCode += "{\n";
            shaderCode += "    Properties\n";
            shaderCode += "    {\n";

            // Properties定義をここに追加
            foreach (var option in _options)
            {
                foreach (var code in option.GetPropertyCode(_refactOption))
                {
                    shaderCode += "        " + code + "\n";
                }
            }
            if (useVertexDataList[13].Count >= 1 || useVertexDataList[14].Count >= 1 || useVertexDataList[15].Count >= 1 || useVertexDataList[16].Count >= 1 ||
                useVertexDataList[17].Count >= 1 || useVertexDataList[18].Count >= 1 || useVertexDataList[19].Count >= 1 || useVertexDataList[20].Count >= 1 ||
                useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
            {
                if (_refactOption.HasFlag(RefactOption.PropertiesToFixedValue))
                {
                    shaderCode += "                //Skipped TimeSpeed Property\n";
                }else
                {
                    shaderCode += "        " + Time._Speed + "(\"" + Time._Speed.Replace("_", "") + "\", float) = 0\n";
                }
            }
            if (useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
            {
                shaderCode += "        [NoScaleOffset]" + Time._Tex + "(\"" + Time._Tex.Replace("_", "") + "\", 2D) = \"white\" {}\n";
            }
            shaderCode += "        _AlphaClipThreshold(\"AlphaClipThreshold\", float) = 0\n";
            shaderCode += "    }\n";
            shaderCode += "    SubShader\n";
            shaderCode += "    {\n";
            shaderCode += "        Tags { \"RenderPipeline\" = \"UniversalPipeline\" \"RenderType\" = \"TransparentCutout\" \"UniversalMaterialType\" = \"Unlit\" \"Queue\" = \"AlphaTest\" }\n";
            shaderCode += "        Pass\n";
            shaderCode += "        {\n";
            shaderCode += "            Name \"Universal Forward\"\n";
            shaderCode += "            Cull Off\n";
            shaderCode += "            ZTest LEqual\n";
            shaderCode += "            ZWrite On\n";
            shaderCode += "\n";

            shaderCode += "            HLSLPROGRAM\n";
            shaderCode += "            #pragma vertex vert\n";
            shaderCode += "            #pragma fragment frag\n";
            shaderCode += "            #include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl\"\n";
            shaderCode += "            #include \"Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl\"\n";
            shaderCode += "            #include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl\"\n";
            shaderCode += "\n";

            shaderCode += "            CBUFFER_START(UnityPerMaterial)\n";
            shaderCode += "                " + "half _AlphaClipThreshold;\n";
            // CBUFFER定義をここに追加
            foreach (var option in _options)
            {
                foreach (var code in option.GetCBufferCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }

            if (useVertexDataList[13].Count >= 1 || useVertexDataList[14].Count >= 1 || useVertexDataList[15].Count >= 1 || useVertexDataList[16].Count >= 1 ||
                useVertexDataList[17].Count >= 1 || useVertexDataList[18].Count >= 1 || useVertexDataList[19].Count >= 1 || useVertexDataList[20].Count >= 1 ||
                useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
            {
                if (_refactOption.HasFlag(RefactOption.PropertiesToFixedValue))
                {
                    shaderCode += "                //Skipped TimeSpeed Property\n";
                }else
                {
                    shaderCode += "                " + "float " + Time._Speed + ";\n";
                }
            }

            shaderCode += "            CBUFFER_END\n";
            shaderCode += "\n";
            shaderCode += "            SAMPLER(SamplerState_Linear_Clamp);\n";
            shaderCode += "            SAMPLER(SamplerState_Linear_Repeat);\n";
            shaderCode += "            SAMPLER(SamplerState_Linear_Mirror);\n";
            shaderCode += "            SAMPLER(SamplerState_Linear_MirrorOnce);\n";
            if (useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
            {
                shaderCode += "            TEXTURE2D(" + Time._Tex + ");\n";
            }

            // Texture定義をここに追加
            foreach (var option in _options)
            {
                foreach (var code in option.GetTextureCode(_refactOption))
                {
                    shaderCode += "            " + code + "\n";
                }
            }
            shaderCode += "\n";

            shaderCode += "            struct appdata\n";
            shaderCode += "            {\n";
            shaderCode += "                float4 vertex : POSITION;\n";
            if(useUVChannelList[5].Count >= 1 || VertexAnimation.IsActive(material) || SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                shaderCode += "                float3 normal : NORMAL;\n";
            }
            if(VertexAnimation.IsActive(material) || UVParallax.IsActive(material))            
            {
                shaderCode += "                float4 tangent : TANGENT;\n";
            }
            shaderCode += "                float4 texCoord0 : TEXCOORD0;\n";
            shaderCode += "                float4 texCoord1 : TEXCOORD1;\n";
            shaderCode += "                float4 texCoord2 : TEXCOORD2;\n";
            shaderCode += "                half4 vertexColor : COLOR;\n";
            shaderCode += "            };\n";
            shaderCode += "\n";


            shaderCode += "            struct v2f\n";
            shaderCode += "            {\n";
            shaderCode += "                float4 positionCS : SV_POSITION;\n";
            shaderCode += "                float4 texCoord0 : TEXCOORD0;\n";
            shaderCode += "                float4 texCoord1 : TEXCOORD1;\n";
            shaderCode += "                float4 texCoord2 : TEXCOORD2;\n";
            shaderCode += "                half4 vertexColor : COLOR;\n";
            var v2fCount = 2;
            foreach (var option in _options)
            {
                foreach (var code in option.GetUseV2fCode(_refactOption))
                {
                    v2fCount++;
                    shaderCode += "                " + code + " : TEXCOORD" + v2fCount + ";\n";
                }
            }
            if (SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                v2fCount++;
                shaderCode += "                float3 worldPos : TEXCOORD" + v2fCount + ";\n";
            }
            if (SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                v2fCount++;
                shaderCode += "                float3 normal : TEXCOORD" + v2fCount + ";\n";
            }
            if(UVParallax.IsActive(material))
            {
                v2fCount++;
                shaderCode += "                float4 tangent : TEXCOORD" + v2fCount + ";\n";
            }
            shaderCode += "            };\n";
            shaderCode += "\n";


            shaderCode += "            v2f vert (appdata v)\n";
            shaderCode += "            {\n";
            shaderCode += "                v2f o;\n";
            shaderCode += "\n";

            shaderCode += "                o.texCoord0 = v.texCoord0;\n";
            shaderCode += "                o.texCoord1 = v.texCoord1;\n";
            shaderCode += "                o.texCoord2 = v.texCoord2;\n";
            shaderCode += "                o.vertexColor = v.vertexColor;\n";
            shaderCode += "                float4 texCoord0 = v.texCoord0;\n";
            shaderCode += "                float4 texCoord1 = v.texCoord1;\n";
            shaderCode += "                float4 texCoord2 = v.texCoord2;\n";
            shaderCode += "                half4 vertexColor = v.vertexColor;\n";
            shaderCode += "\n";

            if (useUVChannelList[1].Count >= 1 || useUVChannelList[2].Count >= 1 || useUVChannelList[3].Count >= 1 || SurfaceFade.IsActive(material) || FakeLight.IsActive(material)  || UVParallax.IsActive(material))
            {
                shaderCode += "                float3 worldPos = TransformObjectToWorld(v.vertex.xyz);\n";
            }
            if (useUVChannelList[4].Count >= 1)
            {
                shaderCode += "                float4 screenPos = ComputeScreenPos(TransformObjectToHClip(v.vertex.xyz));\n";
                shaderCode += "                screenPos.xy = screenPos.xy / screenPos.w;\n";
            }
            if (useUVChannelList[5].Count >= 1)
            {
                shaderCode += "                float3 viewNormal = TransformWorldToViewDir(TransformObjectToWorldDir(v.normal.xyz)) + 0.5;\n";
            }
            if (SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                shaderCode += "                o.worldPos = worldPos;\n";
            }
            if (SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                shaderCode += "                o.normal = v.normal;\n";
            }
            if (UVParallax.IsActive(material))
            {
                shaderCode += "                o.tangent = v.tangent;\n";
            }
            shaderCode += "\n";

            if (useVertexDataList[13].Count >= 1 || useVertexDataList[14].Count >= 1 || useVertexDataList[15].Count >= 1 || useVertexDataList[16].Count >= 1 ||
                useVertexDataList[17].Count >= 1 || useVertexDataList[18].Count >= 1 || useVertexDataList[19].Count >= 1 || useVertexDataList[20].Count >= 1 ||
                useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
            {
                shaderCode += "                float4 time = _Time * " + (_refactOption.HasFlag(RefactOption.PropertiesToFixedValue) ? material.GetFloat(Time._Speed).ToString(CultureInfo.InvariantCulture) : Time._Speed) + ";\n";
                if (useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
                {
                    shaderCode += "                float4 timeMap = SAMPLE_TEXTURE2D_LOD(" + Time._Tex + ", SamplerState_Linear_Clamp, frac(time.yy), 0);\n";
                }
            }

            // 頂点シェーダー早期実行する処理をここに追加
            shaderCode += "//早期計算\n";
            foreach (var option in _options)
            {
                foreach (var code in option.GetVertexHeadCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }

            // 頂点シェーダー処理をここに追加
            shaderCode += "//メイン計算\n";
            foreach (var option in _options)
            {
                foreach (var code in option.GetVertexCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }

            shaderCode += "                o.positionCS = TransformObjectToHClip(v.vertex.xyz);\n";
            if (SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                shaderCode += "                o.worldPos = TransformObjectToWorld(v.vertex.xyz);\n";
            }
            shaderCode += "                return o;\n";
            shaderCode += "            }\n";
            shaderCode += "\n";

            shaderCode += "            half4 frag (v2f i" + (FaceColor.IsActive(material) ? ", half face : VFACE" : "") + ") : SV_Target\n";
            shaderCode += "            {\n";
            shaderCode += "                half4 col = half4(1,1,1,1);\n";
            shaderCode += "                float4 texCoord1 = i.texCoord1;\n";
            shaderCode += "                float4 texCoord2 = i.texCoord2;\n";
            shaderCode += "                half4 vertexColor = i.vertexColor;\n";
            if (UVParallax.IsActive(material))
            {
                shaderCode += "                float4 tangentWS = float4(TransformObjectToWorldDir(i.tangent.xyz), i.tangent.w);\n";
                shaderCode += "                float3 worldNormal = (TransformObjectToWorldDir(i.normal));\n";
                shaderCode += "                float3 unnormalizedNormalWS = worldNormal;\n";
                shaderCode += "                float renormFactor = 1.0 / length(unnormalizedNormalWS);\n";
                shaderCode += "                worldNormal = normalize(unnormalizedNormalWS);\n";
                shaderCode += "                float crossSign = (tangentWS.w > 0.0 ? 1.0 : -1.0)* GetOddNegativeScale();\n";
                shaderCode += "                float3 bitang = crossSign * cross(worldNormal, tangentWS.xyz);\n";
                shaderCode += "                float3 worldSpaceNormal = renormFactor * worldNormal;\n";
                shaderCode += "                float3 worldSpaceTangent = renormFactor * tangentWS.xyz;\n";
                shaderCode += "                float3 worldSpaceBiTangent = renormFactor * bitang;\n";
                shaderCode += "                float3 worldSpaceViewDirection = GetWorldSpaceNormalizeViewDir(i.worldPos);\n";
                shaderCode += "                float3x3 tangentSpaceTransform = float3x3(worldSpaceTangent, worldSpaceBiTangent, worldSpaceNormal);\n";
                shaderCode += "                float3 tangentSpaceViewDirection = mul(tangentSpaceTransform, worldSpaceViewDirection);\n";
            }
            shaderCode += "\n";

            if (useVertexDataList[13].Count >= 1 || useVertexDataList[14].Count >= 1 || useVertexDataList[15].Count >= 1 || useVertexDataList[16].Count >= 1 ||
                useVertexDataList[17].Count >= 1 || useVertexDataList[18].Count >= 1 || useVertexDataList[19].Count >= 1 || useVertexDataList[20].Count >= 1 ||
                useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
            {
                shaderCode += "                float4 time = _Time * " + (_refactOption.HasFlag(RefactOption.PropertiesToFixedValue) ? material.GetFloat(Time._Speed).ToString(CultureInfo.InvariantCulture) : Time._Speed) + ";\n";
                if (useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
                {
                    shaderCode += "                float4 timeMap = SAMPLE_TEXTURE2D(" + Time._Tex + ", SamplerState_Linear_Clamp, frac(time.yy));\n";
                }
            }

            // フラグメントシェーダーの早期実行処理をここに追加（Mask -> SurfaceFade -> その他の順で依存を満たす）
            shaderCode += "//早期計算\n";
            foreach (var option in _options)
            {
                if (option is not MaskTexture && option is not SurfaceFade)
                {
                    continue;
                }
                foreach (var code in option.GetFragmentHeadCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }
            foreach (var option in _options)
            {
                if (option is MaskTexture || option is SurfaceFade)
                {
                    continue;
                }
                foreach (var code in option.GetFragmentHeadCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }

            // フラグメントシェーダー処理をここに追加（汎用版と同じく FakeLight を Dissolve より前に実行）
            shaderCode += "//メイン計算\n";
            foreach (var option in _options)
            {
                if (option is FakeLight)
                {
                    continue;
                }
                if (option is Dissolve)
                {
                    foreach (var flOption in _options)
                    {
                        if (flOption is not FakeLight)
                        {
                            continue;
                        }
                        foreach (var code in flOption.GetFragmentCode(_refactOption))
                        {
                            shaderCode += "                " + code + "\n";
                        }
                    }
                }
                foreach (var code in option.GetFragmentCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }

            if (material.GetInt(SurfaceOptionTransparent._ColorMultiplAlpha) == 1)
            {
                shaderCode += "                col.rgb *= col.a;\n";
            }

            shaderCode += "                clip(col.a - _AlphaClipThreshold);\n";

            shaderCode += "                return col;\n";
            shaderCode += "            }\n";
            shaderCode += "\n";
            shaderCode += "            ENDHLSL\n";
            shaderCode += "        }\n";


            shaderCode += "        Pass\n";
            shaderCode += "        {\n";
            shaderCode += "            Name \"DepthOnly\"\n";
            shaderCode += "            Tags { \"LightMode\" = \"DepthOnly\" }\n";
            shaderCode += "            Cull Off\n";
            shaderCode += "            ZTest LEqual\n";
            shaderCode += "            ZWrite On\n";
            shaderCode += "            ColorMask R\n";
            shaderCode += "\n";

            shaderCode += "            HLSLPROGRAM\n";
            shaderCode += "            #pragma vertex vert\n";
            shaderCode += "            #pragma fragment frag\n";
            shaderCode += "            #include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl\"\n";
            shaderCode += "            #include \"Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl\"\n";
            shaderCode += "            #include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl\"\n";
            shaderCode += "\n";

            shaderCode += "            CBUFFER_START(UnityPerMaterial)\n";
            shaderCode += "                " + "half _AlphaClipThreshold;\n";
            // CBUFFER定義をここに追加
            foreach (var option in _options)
            {
                foreach (var code in option.GetCBufferCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }

            if (useVertexDataList[13].Count >= 1 || useVertexDataList[14].Count >= 1 || useVertexDataList[15].Count >= 1 || useVertexDataList[16].Count >= 1 ||
                useVertexDataList[17].Count >= 1 || useVertexDataList[18].Count >= 1 || useVertexDataList[19].Count >= 1 || useVertexDataList[20].Count >= 1 ||
                useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
            {
                if (_refactOption.HasFlag(RefactOption.PropertiesToFixedValue))
                {
                    shaderCode += "                //Skipped TimeSpeed Property\n";
                }else
                {
                    shaderCode += "                " + "float " + Time._Speed + ";\n";
                }
            }


            shaderCode += "            CBUFFER_END\n";
            shaderCode += "\n";
            shaderCode += "            SAMPLER(SamplerState_Linear_Clamp);\n";
            shaderCode += "            SAMPLER(SamplerState_Linear_Repeat);\n";
            shaderCode += "            SAMPLER(SamplerState_Linear_Mirror);\n";
            shaderCode += "            SAMPLER(SamplerState_Linear_MirrorOnce);\n";
            if (useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
            {
                shaderCode += "            TEXTURE2D(" + Time._Tex + ");\n";
            }

            // Texture定義をここに追加
            foreach (var option in _options)
            {
                foreach (var code in option.GetTextureCode(_refactOption))
                {
                    shaderCode += "            " + code + "\n";
                }
            }
            shaderCode += "\n";

            shaderCode += "            struct appdata\n";
            shaderCode += "            {\n";
            shaderCode += "                float4 vertex : POSITION;\n";
            if(useUVChannelList[5].Count >= 1 || VertexAnimation.IsActive(material) || SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                shaderCode += "                float3 normal : NORMAL;\n";
            }
            if(VertexAnimation.IsActive(material) || UVParallax.IsActive(material))            
            {
                shaderCode += "                float4 tangent : TANGENT;\n";
            }
            shaderCode += "                float4 texCoord0 : TEXCOORD0;\n";
            shaderCode += "                float4 texCoord1 : TEXCOORD1;\n";
            shaderCode += "                float4 texCoord2 : TEXCOORD2;\n";
            shaderCode += "                half4 vertexColor : COLOR;\n";
            shaderCode += "            };\n";
            shaderCode += "\n";


            shaderCode += "            struct v2f\n";
            shaderCode += "            {\n";
            shaderCode += "                float4 positionCS : SV_POSITION;\n";
            shaderCode += "                float4 texCoord0 : TEXCOORD0;\n";
            shaderCode += "                float4 texCoord1 : TEXCOORD1;\n";
            shaderCode += "                float4 texCoord2 : TEXCOORD2;\n";
            shaderCode += "                half4 vertexColor : COLOR;\n";
            v2fCount = 2;
            foreach (var option in _options)
            {
                foreach (var code in option.GetUseV2fCode(_refactOption))
                {
                    v2fCount++;
                    shaderCode += "                " + code + " : TEXCOORD" + v2fCount + ";\n";
                }
            }
            if (SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                v2fCount++;
                shaderCode += "                float3 worldPos : TEXCOORD" + v2fCount + ";\n";
            }
            if (SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                v2fCount++;
                shaderCode += "                float3 normal : TEXCOORD" + v2fCount + ";\n";
            }
            if(UVParallax.IsActive(material))
            {
                v2fCount++;
                shaderCode += "                float4 tangent : TEXCOORD" + v2fCount + ";\n";
            }
            shaderCode += "            };\n";
            shaderCode += "\n";


            shaderCode += "            v2f vert (appdata v)\n";
            shaderCode += "            {\n";
            shaderCode += "                v2f o;\n";
            shaderCode += "\n";

            shaderCode += "                o.texCoord0 = v.texCoord0;\n";
            shaderCode += "                o.texCoord1 = v.texCoord1;\n";
            shaderCode += "                o.texCoord2 = v.texCoord2;\n";
            shaderCode += "                o.vertexColor = v.vertexColor;\n";
            shaderCode += "                float4 texCoord0 = v.texCoord0;\n";
            shaderCode += "                float4 texCoord1 = v.texCoord1;\n";
            shaderCode += "                float4 texCoord2 = v.texCoord2;\n";
            shaderCode += "                half4 vertexColor = v.vertexColor;\n";
            shaderCode += "\n";

            if (useUVChannelList[1].Count >= 1 || useUVChannelList[2].Count >= 1 || useUVChannelList[3].Count >= 1 || SurfaceFade.IsActive(material) || FakeLight.IsActive(material)  || UVParallax.IsActive(material))
            {
                shaderCode += "                float3 worldPos = TransformObjectToWorld(v.vertex.xyz);\n";
            }
            if (useUVChannelList[4].Count >= 1)
            {
                shaderCode += "                float4 screenPos = ComputeScreenPos(TransformObjectToHClip(v.vertex.xyz));\n";
                shaderCode += "                screenPos.xy = screenPos.xy / screenPos.w;\n";
            }
            if (useUVChannelList[5].Count >= 1)
            {
                shaderCode += "                float3 viewNormal = TransformWorldToViewDir(TransformObjectToWorldDir(v.normal.xyz)) + 0.5;\n";
            }
            if (SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                shaderCode += "                o.worldPos = worldPos;\n";
            }
            if (SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                shaderCode += "                o.normal = v.normal;\n";
            }
            if (UVParallax.IsActive(material))
            {
                shaderCode += "                o.tangent = v.tangent;\n";
            }
            shaderCode += "\n";

            if (useVertexDataList[13].Count >= 1 || useVertexDataList[14].Count >= 1 || useVertexDataList[15].Count >= 1 || useVertexDataList[16].Count >= 1 ||
                useVertexDataList[17].Count >= 1 || useVertexDataList[18].Count >= 1 || useVertexDataList[19].Count >= 1 || useVertexDataList[20].Count >= 1 ||
                useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
            {
                shaderCode += "                float4 time = _Time * " + (_refactOption.HasFlag(RefactOption.PropertiesToFixedValue) ? material.GetFloat(Time._Speed).ToString(CultureInfo.InvariantCulture) : Time._Speed) + ";\n";
                if (useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
                {
                    shaderCode += "                float4 timeMap = SAMPLE_TEXTURE2D_LOD(" + Time._Tex + ", SamplerState_Linear_Clamp, frac(time.yy), 0);\n";
                }
            }

            // 頂点シェーダー早期実行する処理をここに追加
            shaderCode += "//早期計算\n";
            foreach (var option in _options)
            {
                foreach (var code in option.GetVertexHeadCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }

            // 頂点シェーダー処理をここに追加
            shaderCode += "//メイン計算\n";
            foreach (var option in _options)
            {
                foreach (var code in option.GetVertexCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }

            shaderCode += "                o.positionCS = TransformObjectToHClip(v.vertex.xyz);\n";
            if (SurfaceFade.IsActive(material) || FakeLight.IsActive(material) || UVParallax.IsActive(material))
            {
                shaderCode += "                o.worldPos = TransformObjectToWorld(v.vertex.xyz);\n";
            }
            shaderCode += "                return o;\n";
            shaderCode += "            }\n";
            shaderCode += "\n";

            shaderCode += "            half4 frag (v2f i" + (FaceColor.IsActive(material) ? ", half face : VFACE" : "") + ") : SV_Target\n";
            shaderCode += "            {\n";
            shaderCode += "                half4 col = half4(1,1,1,1);\n";
            shaderCode += "                float4 texCoord1 = i.texCoord1;\n";
            shaderCode += "                float4 texCoord2 = i.texCoord2;\n";
            shaderCode += "                half4 vertexColor = i.vertexColor;\n";
            if (UVParallax.IsActive(material))
            {
                shaderCode += "                float4 tangentWS = float4(TransformObjectToWorldDir(i.tangent.xyz), i.tangent.w);\n";
                shaderCode += "                float3 worldNormal = (TransformObjectToWorldDir(i.normal));\n";
                shaderCode += "                float3 unnormalizedNormalWS = worldNormal;\n";
                shaderCode += "                float renormFactor = 1.0 / length(unnormalizedNormalWS);\n";
                shaderCode += "                worldNormal = normalize(unnormalizedNormalWS);\n";
                shaderCode += "                float crossSign = (tangentWS.w > 0.0 ? 1.0 : -1.0)* GetOddNegativeScale();\n";
                shaderCode += "                float3 bitang = crossSign * cross(worldNormal, tangentWS.xyz);\n";
                shaderCode += "                float3 worldSpaceNormal = renormFactor * worldNormal;\n";
                shaderCode += "                float3 worldSpaceTangent = renormFactor * tangentWS.xyz;\n";
                shaderCode += "                float3 worldSpaceBiTangent = renormFactor * bitang;\n";
                shaderCode += "                float3 worldSpaceViewDirection = GetWorldSpaceNormalizeViewDir(i.worldPos);\n";
                shaderCode += "                float3x3 tangentSpaceTransform = float3x3(worldSpaceTangent, worldSpaceBiTangent, worldSpaceNormal);\n";
                shaderCode += "                float3 tangentSpaceViewDirection = mul(tangentSpaceTransform, worldSpaceViewDirection);\n";
            }
            shaderCode += "\n";

            if (useVertexDataList[13].Count >= 1 || useVertexDataList[14].Count >= 1 || useVertexDataList[15].Count >= 1 || useVertexDataList[16].Count >= 1 ||
                useVertexDataList[17].Count >= 1 || useVertexDataList[18].Count >= 1 || useVertexDataList[19].Count >= 1 || useVertexDataList[20].Count >= 1 ||
                useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
            {
                shaderCode += "                float4 time = _Time * " + (_refactOption.HasFlag(RefactOption.PropertiesToFixedValue) ? material.GetFloat(Time._Speed).ToString(CultureInfo.InvariantCulture) : Time._Speed) + ";\n";
                if (useVertexDataList[21].Count >= 1 || useVertexDataList[22].Count >= 1 || useVertexDataList[23].Count >= 1 || useVertexDataList[24].Count >= 1)
                {
                    shaderCode += "                float4 timeMap = SAMPLE_TEXTURE2D(" + Time._Tex + ", SamplerState_Linear_Clamp, frac(time.yy));\n";
                }
            }

            // フラグメントシェーダーの早期実行処理をここに追加（Mask -> SurfaceFade -> その他の順で依存を満たす）
            shaderCode += "//早期計算\n";
            foreach (var option in _options)
            {
                if (option is not MaskTexture && option is not SurfaceFade)
                {
                    continue;
                }
                foreach (var code in option.GetFragmentHeadCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }
            foreach (var option in _options)
            {
                if (option is MaskTexture || option is SurfaceFade)
                {
                    continue;
                }
                foreach (var code in option.GetFragmentHeadCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }

            // フラグメントシェーダー処理をここに追加（汎用版と同じく FakeLight を Dissolve より前に実行）
            shaderCode += "//メイン計算\n";
            foreach (var option in _options)
            {
                if (option is FakeLight)
                {
                    continue;
                }
                if (option is Dissolve)
                {
                    foreach (var flOption in _options)
                    {
                        if (flOption is not FakeLight)
                        {
                            continue;
                        }
                        foreach (var code in flOption.GetFragmentCode(_refactOption))
                        {
                            shaderCode += "                " + code + "\n";
                        }
                    }
                }
                foreach (var code in option.GetFragmentCode(_refactOption))
                {
                    shaderCode += "                " + code + "\n";
                }
            }

            if (material.GetInt(SurfaceOptionTransparent._ColorMultiplAlpha) == 1)
            {
                shaderCode += "                col.rgb *= col.a;\n";
            }

            shaderCode += "                clip(col.a - _AlphaClipThreshold);\n";

            shaderCode += "                return i.positionCS.z;\n";
            shaderCode += "            }\n";
            shaderCode += "\n";





            shaderCode += "            ENDHLSL\n";
            shaderCode += "        }\n";
            shaderCode += "    }\n";
            shaderCode += "    CustomEditor \"UniVFX.Editor.UniVFXUniqueCutoutInspector\"\n";
            shaderCode += "}\n";

            UniVFXUniqueShaderPathUtility.TryWriteAndAssignGeneratedShader(material, path, shaderCode);
        }
    }
}