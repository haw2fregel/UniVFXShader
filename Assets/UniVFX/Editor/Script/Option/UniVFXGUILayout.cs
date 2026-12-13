using UnityEngine;
using UnityEditor;
using System;
using System.Globalization;

namespace UniVFX.Editor
{
    public static class UniVFXGUILayout
    {
        public readonly static string[] _CanvasUVChannelOption = { "TEXCOORD", "TEXCOORD1", "ScreenPosition", "RotateUV", "FripBookUV", "BendUV" };
        public static string[] GetUVChannelOption(bool isCanvas) => isCanvas ? _CanvasUVChannelOption : _UVChannelOption;
        public readonly static string[] _CanvasUVChannelOptionVert = { "TEXCOORD", "TEXCOORD1", "ScreenPosition", "RotateUV", "FripBookUV" };
        public readonly static string[] _UVChannelOption = { "TEXCOORD", "PositionZFace", "PositionYFace", "PositionXFace", "ScreenPosition", "ViewNormal", "RotateUV", "FripBookUV", "BendUV" };
        public readonly static string[] _UVChannelOptionVert = { "TEXCOORD", "PositionZFace", "PositionYFace", "PositionXFace", "ScreenPosition", "ViewNormal", "RotateUV", "FripBookUV" };
        public static string GetVertUVName(int index, Material mat, bool isCanvas)
        {
            if(isCanvas)
            {
                return GetVertUVNameCanvas(index, mat);
            }
            else
            {
                return GetVertUVName(index, mat);
            }
        }
        static string GetVertUVName(int index, Material mat)
        {
            switch (index)
            {
                case 0:
                    return "texCoord0.xy";
                case 1:
                    return "worldPos.xy";
                case 2:
                    return "worldPos.xz";
                case 3:
                    return "worldPos.yz";
                case 4:
                    return "screenPos.xy";
                case 5:
                    return "viewNormal.xy";
                case 6:
                    if (mat.GetInt("_ROTATEUVENABLE") == 1)
                    {
                        return "rotateUV.xy";
                    }
                    else
                    {
                        return "texCoord0.xy";
                    }
                case 7:
                    if (mat.GetInt("_FRIPBOOK") == 1)
                    {
                        return "fripBookUV.xy";
                    }
                    else
                    {
                        return "texCoord0.xy";
                    }
                case 8:
                        return "texCoord0.xy";
                default:
                    return "uv";
                }
        }
        static string GetVertUVNameCanvas(int index, Material mat)
        {
            switch (index)
            {
                case 0:
                    return "texCoord0.xy";
                case 1:
                    return "texCoord1.xy";
                case 2:
                    return "screenPos.xy";
                case 3:
                    if (mat.GetInt("_ROTATEUVENABLE") == 1)
                    {
                        return "rotateUV.xy";
                    }
                    else
                    {
                        return "texCoord0.xy";
                    }
                case 4:
                    if (mat.GetInt("_FRIPBOOK") == 1)
                    {
                        return "fripBookUV.xy";
                    }
                    else
                    {
                        return "texCoord0.xy";
                    }
                case 5:
                    return "texCoord0.xy";
                default:
                    return "uv";
                }
        }
        public readonly static string[] _WrapMode = { "Clamp", "Repeat", "Mirror", "MirrorOnce" };
        public static string GetSamplerName(int index)
        {
            switch (index)
            {
                case 0:
                    return "SamplerState_Linear_Clamp";
                case 1:
                    return "SamplerState_Linear_Repeat";
                case 2:
                    return "SamplerState_Linear_Mirror";
                case 3:
                    return "SamplerState_Linear_MirrorOnce";
                default:
                    return "SamplerState_Linear_Clamp";
            }
        }


        public static void UVGUILayout(ref Material mat, ref bool viewGUI, string property, bool isCamvas)
        {
            if (isCamvas)
            {
                CanvasUVGUILayout(ref mat, ref viewGUI, property);
            }
            else
            {
                UVGUILayout(ref mat, ref viewGUI, property);
            }
        }

        public static void UVGUILayoutVert(ref Material mat, ref bool viewGUI, string property, bool isCamvas)
        {
            if (isCamvas)
            {
                CanvasUVGUILayoutVert(ref mat, ref viewGUI, property);
            }
            else
            {
                UVGUILayoutVert(ref mat, ref viewGUI, property);
            }
        }

        public static void UVGUILayoutClamp(ref Material mat, ref bool viewGUI, string property, bool isCamvas)
        {
            if (isCamvas)
            {
                CanvasUVGUILayoutClamp(ref mat, ref viewGUI, property);
            }
            else
            {
                UVGUILayoutClamp(ref mat, ref viewGUI, property);
            }
        }

        /// MARK: UVGUILayout
        /// <summary>
        /// UVField表示のテンプレ
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="viewGUI"></param>
        /// <param name="property">uv name, "+Transform" "+Transform_Index" "+Transform_Sampler"</param>
        static void UVGUILayout(ref Material mat, ref bool viewGUI, string property)
        {
            viewGUI = EditorGUILayout.Foldout(viewGUI, "UV");
            if (viewGUI)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                using (new EditorGUILayout.VerticalScope("Box"))
                {
                    GUI.color = new Color(1f, 1f, 1f, 1.0f);

                    var index = OptionPopupField(ref mat, property + "Transform_Index", "UV Channel", _UVChannelOption);
                    OptionPopupField(ref mat, property + "Transform_Sampler", "Wrap Mode", _WrapMode);
                    OptionFloatField(ref mat, property + "Transform", "Tile X", 0);
                    OptionFloatField(ref mat, property + "Transform", "Tile Y", 1);
                    OptionFloatField(ref mat, property + "Transform", "Offset X", 2);
                    OptionFloatField(ref mat, property + "Transform", "Offset Y", 3);

                    if (index == 6 && !UVRotate.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV Rotate Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVRotate.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                    if (index == 7 && !UVFripBook.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV FripBook Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVFripBook.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                    if (index == 8 && !UVBend.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV Bend Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVBend.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }
                }
            }
        }

        /// MARK: UVGUILayout
        /// <summary>
        /// UVField表示のテンプレ
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="viewGUI"></param>
        /// <param name="property">uv name, "+Transform" "+Transform_Index" "+Transform_Sampler"</param>
        static void CanvasUVGUILayout(ref Material mat, ref bool viewGUI, string property)
        {
            viewGUI = EditorGUILayout.Foldout(viewGUI, "UV");
            if (viewGUI)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                using (new EditorGUILayout.VerticalScope("Box"))
                {
                    GUI.color = new Color(1f, 1f, 1f, 1.0f);

                    var index = OptionPopupField(ref mat, property + "Transform_Index", "UV Channel", _CanvasUVChannelOption);
                    OptionPopupField(ref mat, property + "Transform_Sampler", "Wrap Mode", _WrapMode);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Tile X", 0);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Tile Y", 1);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Offset X", 2);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Offset Y", 3);

                    if (index == 3 && !UVRotate.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV Rotate Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVRotate.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                    if (index == 4 && !UVFripBook.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV FripBook Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVFripBook.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                    if (index == 5 && !UVBend.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV Bend Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVBend.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }
                }
            }
        }

        /// MARK: UVGUILayout
        /// <summary>
        /// UVField表示のテンプレ
        /// 頂点シェーダー上でサンプルするテクスチャ用 
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="viewGUI"></param>
        /// <param name="property">uv name, "+Transform" "+Transform_Index" "+Transform_Sampler"</param>
        static void UVGUILayoutVert(ref Material mat, ref bool viewGUI, string property)
        {
            viewGUI = EditorGUILayout.Foldout(viewGUI, "UV");
            if (viewGUI)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                using (new EditorGUILayout.VerticalScope("Box"))
                {
                    GUI.color = new Color(1f, 1f, 1f, 1.0f);

                    var index = OptionPopupField(ref mat, property + "Transform_Index", "UV Channel", _UVChannelOptionVert);
                    OptionPopupField(ref mat, property + "Transform_Sampler", "Wrap Mode", _WrapMode);
                    OptionFloatField(ref mat, property + "Transform", "Tile X", 0);
                    OptionFloatField(ref mat, property + "Transform", "Tile Y", 1);
                    OptionFloatField(ref mat, property + "Transform", "Offset X", 2);
                    OptionFloatField(ref mat, property + "Transform", "Offset Y", 3);


                    if (index == 6 && !UVRotate.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV Rotate Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVRotate.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                    if (index == 7 && !UVFripBook.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV FripBook Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVFripBook.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }
                }
            }
        }

        /// MARK: CanvasUVGUILayoutVert
        /// <summary>
        /// UVField表示のテンプレ
        /// 頂点シェーダー上でサンプルするテクスチャ用 
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="viewGUI"></param>
        /// <param name="property">uv name, "+Transform" "+Transform_Index" "+Transform_Sampler"</param>
        static void CanvasUVGUILayoutVert(ref Material mat, ref bool viewGUI, string property)
        {
            viewGUI = EditorGUILayout.Foldout(viewGUI, "UV");
            if (viewGUI)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                using (new EditorGUILayout.VerticalScope("Box"))
                {
                    GUI.color = new Color(1f, 1f, 1f, 1.0f);

                    var index = OptionPopupField(ref mat, property + "Transform_Index", "UV Channel", _CanvasUVChannelOptionVert);
                    OptionPopupField(ref mat, property + "Transform_Sampler", "Wrap Mode", _WrapMode);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Tile X", 0);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Tile Y", 1);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Offset X", 2);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Offset Y", 3);


                    if (index == 3 && !UVRotate.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV Rotate Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVRotate.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                    if (index == 4 && !UVFripBook.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV FripBook Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVFripBook.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }
                }
            }
        }

        /// MARK: UVGUILayoutClamp
        /// <summary>
        /// UVField表示のテンプレ　WrapModeなし
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="viewGUI"></param>
        /// <param name="property">uv name, "+Transform" "+Transform_Index"</param>
        static void UVGUILayoutClamp(ref Material mat, ref bool viewGUI, string property)
        {
            viewGUI = EditorGUILayout.Foldout(viewGUI, "UV");
            if (viewGUI)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                using (new EditorGUILayout.VerticalScope("Box"))
                {
                    GUI.color = new Color(1f, 1f, 1f, 1.0f);

                    var index = OptionPopupField(ref mat, property + "Transform_Index", "UV Channel", _UVChannelOption);
                    OptionFloatField(ref mat, property + "Transform", "Tile X", 0);
                    OptionFloatField(ref mat, property + "Transform", "Tile Y", 1);
                    OptionFloatField(ref mat, property + "Transform", "Offset X", 2);
                    OptionFloatField(ref mat, property + "Transform", "Offset Y", 3);

                    if (index == 6 && !UVRotate.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV Rotate Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVRotate.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                    if (index == 7 && !UVFripBook.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV FripBook Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVFripBook.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                    if (index == 8 && !UVBend.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV Bend Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVBend.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                }
            }
        }

        /// MARK: CanvasUVGUILayoutClamp
        /// <summary>
        /// UVField表示のテンプレ　WrapModeなし
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="viewGUI"></param>
        /// <param name="property">uv name, "+Transform" "+Transform_Index"</param>
        static void CanvasUVGUILayoutClamp(ref Material mat, ref bool viewGUI, string property)
        {
            viewGUI = EditorGUILayout.Foldout(viewGUI, "UV");
            if (viewGUI)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                using (new EditorGUILayout.VerticalScope("Box"))
                {
                    GUI.color = new Color(1f, 1f, 1f, 1.0f);

                    var index = OptionPopupField(ref mat, property + "Transform_Index", "UV Channel", _CanvasUVChannelOption);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Tile X", 0);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Tile Y", 1);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Offset X", 2);
                    CanvasOptionFloatField(ref mat, property + "Transform", "Offset Y", 3);

                    if (index == 3 && !UVRotate.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV Rotate Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVRotate.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                    if (index == 4 && !UVFripBook.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV FripBook Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVFripBook.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                    if (index == 5 && !UVBend.IsActive(mat))
                    {
                        var rect = EditorGUILayout.GetControlRect();
                        rect.height = 40;
                        rect.xMin += 30;
                        EditorGUI.HelpBox(rect, "Please UV Bend Active", MessageType.Warning);
                        rect.xMin = rect.xMax - 70;
                        if (GUI.Button(rect, "Fix now"))
                        {
                            UVBend.SetActive(mat, true);
                        }
                        EditorGUILayout.GetControlRect();
                    }

                }
            }
        }


        public static void OptionFloatField(ref Material mat, string property, string label, int index, bool isCanvas)
        {
            if (isCanvas)
            {
                CanvasOptionFloatField(ref mat, property, label, index);
            }
            else
            {
                OptionFloatField(ref mat, property, label, index);
            }
        }

        /// MARK: OptionFloatField
        /// <summary>
        /// Vector４プロパティ
        /// indexで指定した項目のみ編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">vector4 name, "+_Data"</param>
        /// <param name="label">display name</param>
        /// <param name="index">0~3 vector index</param>
        static void OptionFloatField(ref Material mat, string property, string label, int index)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetVector(property);
                var customData = mat.GetVector(property + "_Data");

                EditorGUI.BeginChangeCheck();

                switch (index)
                {
                    case 0:
                        customData.x = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.x));
                        if (customData.x == (int)VertexData.Input)
                        {
                            value.x = EditorGUILayout.FloatField("", value.x, GUILayout.Width(100));
                        }
                        break;

                    case 1:
                        customData.y = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.y));
                        if (customData.y == (int)VertexData.Input)
                        {
                            value.y = EditorGUILayout.FloatField("", value.y, GUILayout.Width(100));
                        }
                        break;

                    case 2:
                        customData.z = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.z));
                        if (customData.z == (int)VertexData.Input)
                        {
                            value.z = EditorGUILayout.FloatField("", value.z, GUILayout.Width(100));
                        }
                        break;

                    case 3:
                        customData.w = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.w));
                        if (customData.w == (int)VertexData.Input)
                        {
                            value.w = EditorGUILayout.FloatField("", value.w, GUILayout.Width(100));
                        }
                        break;

                    default:
                        break;
                }

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetVector(property, value);
                    mat.SetVector(property + "_Data", customData);
                }

            }
        }

        /// MARK: OptionFloatField
        /// <summary>
        /// Vector４プロパティ
        /// indexで指定した項目のみ編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">vector4 name, "+_Data"</param>
        /// <param name="label">display name</param>
        /// <param name="index">0~3 vector index</param>
        static void CanvasOptionFloatField(ref Material mat, string property, string label, int index)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetVector(property);
                var customData = mat.GetVector(property + "_Data");

                EditorGUI.BeginChangeCheck();

                switch (index)
                {
                    case 0:
                        customData.x = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.x));
                        if (customData.x == (int)CanvasVertexData.Input)
                        {
                            value.x = EditorGUILayout.FloatField("", value.x, GUILayout.Width(100));
                        }
                        break;

                    case 1:
                        customData.y = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.y));
                        if (customData.y == (int)CanvasVertexData.Input)
                        {
                            value.y = EditorGUILayout.FloatField("", value.y, GUILayout.Width(100));
                        }
                        break;

                    case 2:
                        customData.z = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.z));
                        if (customData.z == (int)CanvasVertexData.Input)
                        {
                            value.z = EditorGUILayout.FloatField("", value.z, GUILayout.Width(100));
                        }
                        break;

                    case 3:
                        customData.w = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.w));
                        if (customData.w == (int)CanvasVertexData.Input)
                        {
                            value.w = EditorGUILayout.FloatField("", value.w, GUILayout.Width(100));
                        }
                        break;

                    default:
                        break;
                }

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetVector(property, value);
                    mat.SetVector(property + "_Data", customData);
                }

            }
        }

        /// <summary>
        /// floatプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">float name</param>
        /// <param name="label">display name</param>
        /// <returns></returns>
        public static float FloatField(ref Material mat, string property, string label)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetFloat(property);

                EditorGUI.BeginChangeCheck();

                value = EditorGUILayout.FloatField(label, value);

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetFloat(property, value);
                }
                return value;
            }
        }

        /// MARK: IntSlider
        /// <summary>
        /// Intプロパティの編集
        /// CustomDataなし
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">int name</param>
        /// <param name="label">display name</param>
        /// <param name="min">slider min</param>
        /// <param name="max">slider max</param>
        /// <returns></returns>
        public static int IntSlider(ref Material mat, string property, string label, int min, int max)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetInt(property);

                EditorGUI.BeginChangeCheck();

                value = EditorGUILayout.IntSlider(label, value, min, max);

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetInt(property, value);
                }
                return value;
            }
        }


        public static int OptionIntSlider(ref Material mat, string property, string label, int min, int max, bool isCanvas)
        {
            if (isCanvas)
            {
                return CanvasOptionIntSlider(ref mat, property, label, min, max);
            }
            else
            {
                return OptionIntSlider(ref mat, property, label, min, max);
            }
        }

        /// MARK: OptionIntSlider
        /// <summary>
        /// Intプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">vector4 name, "+_Data"</param>
        /// <param name="label">display name</param>
        /// <param name="min">slider min</param>
        /// <param name="max">slider max</param>
        /// <returns></returns>
        static int OptionIntSlider(ref Material mat, string property, string label, int min, int max)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetInt(property);
                var customData = mat.GetInt(property + "_Data");

                EditorGUI.BeginChangeCheck();

                customData = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData));
                if (customData == (int)VertexData.Input)
                {
                    value = EditorGUILayout.IntSlider(value, min, max);
                }

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetInt(property, value);
                    mat.SetInt(property + "_Data", customData);
                }

                return (int)value;

            }
        }

        /// MARK: CanvasOptionIntSlider
        /// <summary>
        /// Intプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">vector4 name, "+_Data"</param>
        /// <param name="label">display name</param>
        /// <param name="min">slider min</param>
        /// <param name="max">slider max</param>
        /// <returns></returns>
        static int CanvasOptionIntSlider(ref Material mat, string property, string label, int min, int max)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetInt(property);
                var customData = mat.GetInt(property + "_Data");

                EditorGUI.BeginChangeCheck();

                customData = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData));
                if (customData == (int)CanvasVertexData.Input)
                {
                    value = EditorGUILayout.IntSlider(value, min, max);
                }

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetInt(property, value);
                    mat.SetInt(property + "_Data", customData);
                }

                return (int)value;

            }
        }

        /// MARK: OptionIntSlider
        /// <summary>
        /// Intプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">vector4 name, "+_Data"</param>
        /// <param name="label">display name</param>
        /// <param name="index">0~3 vector index</param>
        /// <param name="min">slider min</param>
        /// <param name="max">slider max</param>
        /// <returns></returns>
        
        public static int OptionIntSlider(ref Material mat, string property, string label, int index, int min, int max, bool isCanvas)
        {
            if (isCanvas)
            {
                return CanvasOptionIntSlider(ref mat, property, label, index, min, max);
            }
            else
            {
                return OptionIntSlider(ref mat, property, label, index, min, max);
            }
        }

        static int OptionIntSlider(ref Material mat, string property, string label, int index, int min, int max)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetVector(property);
                var customData = mat.GetVector(property + "_Data");

                EditorGUI.BeginChangeCheck();

                switch (index)
                {
                    case 0:
                        customData.x = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.x));
                        if (customData.x == (int)VertexData.Input)
                        {
                            value.x = EditorGUILayout.IntSlider((int)value.x, min, max);
                        }
                        break;

                    case 1:
                        customData.y = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.y));
                        if (customData.y == (int)VertexData.Input)
                        {
                            value.y = EditorGUILayout.IntSlider((int)value.y, min, max);
                        }
                        break;

                    case 2:
                        customData.z = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.z));
                        if (customData.z == (int)VertexData.Input)
                        {
                            value.z = EditorGUILayout.IntSlider((int)value.z, min, max);
                        }
                        break;

                    case 3:
                        customData.w = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.w));
                        if (customData.w == (int)VertexData.Input)
                        {
                            value.w = EditorGUILayout.IntSlider((int)value.w, min, max);
                        }
                        break;

                    default:
                        break;
                }


                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetVector(property, value);
                    mat.SetVector(property + "_Data", customData);
                }

                switch (index)
                {
                    case 0:
                        return (int)value.x;
                    case 1:
                        return (int)value.y;
                    case 2:
                        return (int)value.z;
                    case 3:
                        return (int)value.w;
                    default:
                        return 0;
                }
            }
        }

        /// MARK: CanvasOptionIntSlider
        /// <summary>
        /// Intプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">vector4 name, "+_Data"</param>
        /// <param name="label">display name</param>
        /// <param name="index">0~3 vector index</param>
        /// <param name="min">slider min</param>
        /// <param name="max">slider max</param>
        /// <returns></returns>
        static int CanvasOptionIntSlider(ref Material mat, string property, string label, int index, int min, int max)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetVector(property);
                var customData = mat.GetVector(property + "_Data");

                EditorGUI.BeginChangeCheck();

                switch (index)
                {
                    case 0:
                        customData.x = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.x));
                        if (customData.x == (int)CanvasVertexData.Input)
                        {
                            value.x = EditorGUILayout.IntSlider((int)value.x, min, max);
                        }
                        break;

                    case 1:
                        customData.y = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.y));
                        if (customData.y == (int)CanvasVertexData.Input)
                        {
                            value.y = EditorGUILayout.IntSlider((int)value.y, min, max);
                        }
                        break;

                    case 2:
                        customData.z = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.z));
                        if (customData.z == (int)CanvasVertexData.Input)
                        {
                            value.z = EditorGUILayout.IntSlider((int)value.z, min, max);
                        }
                        break;

                    case 3:
                        customData.w = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.w));
                        if (customData.w == (int)CanvasVertexData.Input)
                        {
                            value.w = EditorGUILayout.IntSlider((int)value.w, min, max);
                        }
                        break;

                    default:
                        break;
                }


                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetVector(property, value);
                    mat.SetVector(property + "_Data", customData);
                }

                switch (index)
                {
                    case 0:
                        return (int)value.x;
                    case 1:
                        return (int)value.y;
                    case 2:
                        return (int)value.z;
                    case 3:
                        return (int)value.w;
                    default:
                        return 0;
                }
            }
        }

        /// MARK: Slider
        /// <summary>
        /// floatプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">float name</param>
        /// <param name="label">display name</param>
        /// <param name="min">slider min</param>
        /// <param name="max">slider max</param>
        public static void Slider(ref Material mat, string property, string label, float min, float max)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetFloat(property);

                EditorGUI.BeginChangeCheck();

                value = EditorGUILayout.Slider(label, value, min, max);

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetFloat(property, value);
                }
            }
        }

        public static void OptionSlider(ref Material mat, string property, string label, float min, float max, bool isCanvas)
        {
            if (isCanvas)
            {
                CanvasOptionSlider(ref mat, property, label, min, max);
            }
            else
            {
                OptionSlider(ref mat, property, label, min, max);
            }
        }

        /// MARK: OptionSlider
        /// <summary>
        /// floatプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">float name, "+_Data"</param>
        /// <param name="label">display name</param>
        /// <param name="min">slider min</param>
        /// <param name="max">slider max</param>
        static void OptionSlider(ref Material mat, string property, string label, float min, float max)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetFloat(property);
                var customData = mat.GetInt(property + "_Data");

                EditorGUI.BeginChangeCheck();

                customData = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData));
                if (customData == (int)VertexData.Input)
                {
                    value = EditorGUILayout.Slider(value, min, max);
                }

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetFloat(property, value);
                    mat.SetInt(property + "_Data", customData);
                }
            }
        }

        /// MARK: CanvasOptionSlider
        /// <summary>
        /// floatプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">float name, "+_Data"</param>
        /// <param name="label">display name</param>
        /// <param name="min">slider min</param>
        /// <param name="max">slider max</param>
        static void CanvasOptionSlider(ref Material mat, string property, string label, float min, float max)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetFloat(property);
                var customData = mat.GetInt(property + "_Data");

                EditorGUI.BeginChangeCheck();

                customData = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData));
                if (customData == (int)CanvasVertexData.Input)
                {
                    value = EditorGUILayout.Slider(value, min, max);
                }

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetFloat(property, value);
                    mat.SetInt(property + "_Data", customData);
                }
            }
        }

        public static void OptionSlider(ref Material mat, string property, string label, int index, float min, float max, bool isCanvas)
        {
            if (isCanvas)
            {
                CanvasOptionSlider(ref mat, property, label, index, min, max);
            }
            else
            {
                OptionSlider(ref mat, property, label, index, min, max);
            }
        }

        /// MARK: OptionSlider
        /// <summary>
        /// Vector４プロパティ
        /// indexで指定した項目のみ編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">vector4 name, "+_Data"</param>
        /// <param name="label">display name</param>
        /// <param name="index">0~3 vector index</param>
        /// <param name="min">slider min</param>
        /// <param name="max">slider max</param>
        static void OptionSlider(ref Material mat, string property, string label, int index, float min, float max)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetVector(property);
                var customData = mat.GetVector(property + "_Data");

                EditorGUI.BeginChangeCheck();

                switch (index)
                {
                    case 0:
                        customData.x = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.x));
                        if (customData.x == (int)VertexData.Input)
                        {
                            value.x = EditorGUILayout.Slider(value.x, min, max);
                        }
                        break;

                    case 1:
                        customData.y = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.y));
                        if (customData.y == (int)VertexData.Input)
                        {
                            value.y = EditorGUILayout.Slider(value.y, min, max);
                        }
                        break;

                    case 2:
                        customData.z = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.z));
                        if (customData.z == (int)VertexData.Input)
                        {
                            value.z = EditorGUILayout.Slider(value.z, min, max);
                        }
                        break;

                    case 3:
                        customData.w = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexData)customData.w));
                        if (customData.w == (int)VertexData.Input)
                        {
                            value.w = EditorGUILayout.Slider(value.w, min, max);
                        }
                        break;

                    default:
                        break;
                }


                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetVector(property, value);
                    mat.SetVector(property + "_Data", customData);
                }
            }
        }

        /// MARK: CanvasOptionSlider
        /// <summary>
        /// Vector４プロパティ
        /// indexで指定した項目のみ編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">vector4 name, "+_Data"</param>
        /// <param name="label">display name</param>
        /// <param name="index">0~3 vector index</param>
        /// <param name="min">slider min</param>
        /// <param name="max">slider max</param>
        static void CanvasOptionSlider(ref Material mat, string property, string label, int index, float min, float max)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetVector(property);
                var customData = mat.GetVector(property + "_Data");

                EditorGUI.BeginChangeCheck();

                switch (index)
                {
                    case 0:
                        customData.x = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.x));
                        if (customData.x == (int)CanvasVertexData.Input)
                        {
                            value.x = EditorGUILayout.Slider(value.x, min, max);
                        }
                        break;

                    case 1:
                        customData.y = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.y));
                        if (customData.y == (int)CanvasVertexData.Input)
                        {
                            value.y = EditorGUILayout.Slider(value.y, min, max);
                        }
                        break;

                    case 2:
                        customData.z = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.z));
                        if (customData.z == (int)CanvasVertexData.Input)
                        {
                            value.z = EditorGUILayout.Slider(value.z, min, max);
                        }
                        break;

                    case 3:
                        customData.w = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexData)customData.w));
                        if (customData.w == (int)CanvasVertexData.Input)
                        {
                            value.w = EditorGUILayout.Slider(value.w, min, max);
                        }
                        break;

                    default:
                        break;
                }


                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetVector(property, value);
                    mat.SetVector(property + "_Data", customData);
                }
            }
        }

        public static void OptionColorField(ref Material mat, string property, string label, bool isCanvas)
        {
            if (isCanvas)
            {
                CanvasOptionColorField(ref mat, property, label);
            }
            else
            {
                OptionColorField(ref mat, property, label);
            }
        }

        /// MARK: OptionColorField
        /// <summary>
        /// Colorプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">color name, "+_Data"</param>
        /// <param name="label">display name</param>
        static void OptionColorField(ref Material mat, string property, string label)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var color = mat.GetColor(property);
                var customData = mat.GetInt(property + "_Data");

                EditorGUI.BeginChangeCheck();

                customData = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (VertexColorData)customData));
                if (customData == (int)VertexColorData.Input)
                {
                    color = EditorGUILayout.ColorField(new GUIContent(""), color, true, true, true);
                }

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetColor(property, color);
                    mat.SetInt(property + "_Data", customData);
                }
            }
        }

        /// MARK: CanvasOptionColorField
        /// <summary>
        /// Colorプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">color name, "+_Data"</param>
        /// <param name="label">display name</param>
        static void CanvasOptionColorField(ref Material mat, string property, string label)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var color = mat.GetColor(property);
                var customData = mat.GetInt(property + "_Data");

                EditorGUI.BeginChangeCheck();

                customData = Convert.ToInt32(EditorGUILayout.EnumPopup(label, (CanvasVertexColorData)customData));
                if (customData == (int)CanvasVertexColorData.Input)
                {
                    color = EditorGUILayout.ColorField(new GUIContent(""), color, true, true, true);
                }

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetColor(property, color);
                    mat.SetInt(property + "_Data", customData);
                }
            }
        }

        /// MARK: OptionTextureField
        /// <summary>
        /// Textureプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">texture name</param>
        /// <param name="label">display name</param>
        public static void OptionTextureField(ref Material mat, string property, string label)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var tex = mat.GetTexture(property);

                EditorGUI.BeginChangeCheck();

                tex = EditorGUILayout.ObjectField(label, tex, typeof(Texture), false) as Texture;

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetTexture(property, tex);
                }
            }
        }

        /// MARK: OptionBoolField
        /// <summary>
        /// Boolプロパティの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">bool name</param>
        /// <param name="label">display name</param>
        /// <returns></returns>
        public static bool OptionBoolField(ref Material mat, string property, string label)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetInt(property) == 1;

                EditorGUI.BeginChangeCheck();

                value = EditorGUILayout.Toggle(label, value);

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetInt(property, value ? 1 : 0);
                }

                return value;
            }
        }

        /// MARK: OptionKeywordField
        /// <summary>
        /// KeyWordの編集
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">Keyword name</param>
        /// <param name="label">display name</param>
        /// <returns>result bool</returns>
        public static bool OptionKeywordField(ref Material mat, string property, string label)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.IsKeywordEnabled(property);

                EditorGUI.BeginChangeCheck();

                value = EditorGUILayout.Toggle(label, value);

                if (EditorGUI.EndChangeCheck())
                {
                    if (value)
                    {
                        mat.EnableKeyword(property);
                    }
                    else
                    {
                        mat.DisableKeyword(property);
                    }
                }

                return value;
            }
        }

        /// MARK: OptionPopupField
        /// <summary>
        /// intプロパティの編集
        /// optionでPopup項目を指定
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property">int name</param>
        /// <param name="label">display name</param>
        /// <param name="option">Pupup Options string[]</param>
        /// <returns>result index</returns>
        public static int OptionPopupField(ref Material mat, string property, string label, string[] option)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = mat.GetInt(property);

                EditorGUI.BeginChangeCheck();

                value = EditorGUILayout.Popup(label, value, option);

                if (EditorGUI.EndChangeCheck())
                {
                    mat.SetInt(property, value);
                }

                return value;
            }
        }

        public static Vector4 VaridateCustomDataVector(ref Material mat, string property, bool isCamvas)
        {
            if (isCamvas)
            {
                return VaridateCanvasCustomDataVector(ref mat, property);
            }
            else
            {
                return VaridateCustomDataVector(ref mat, property);
            }
        }

        public static int VaridateCustomDataInt(ref Material mat, string property, bool isCamvas)
        {
            if (isCamvas)
            {
                return VaridateCanvasCustomDataInt(ref mat, property);
            }
            else
            {
                return VaridateCustomDataInt(ref mat, property);
            }
        }

        public static int VaridateCustomColorDataInt(ref Material mat, string property, bool isCamvas)
        {
            if (isCamvas)
            {
                return VaridateCanvasCustomColorDataInt(ref mat, property);
            }
            else
            {
                return VaridateCustomColorDataInt(ref mat, property);
            }
        }

        /// MARK: VaridateVertexDataVector
        /// <summary>
        /// プロパティがEnumの範囲内かチェック
        /// 範囲外の場合は０に変更
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property"></param>
        /// <returns></returns>
        static Vector4 VaridateCustomDataVector(ref Material mat, string property)
        {
            var value = mat.GetVector(property + "_Data");
            var length = Enum.GetValues(typeof(VertexData)).Length;
            var changed = false;
            if (value.x < 0 || value.x >= length)
            {
                value.x = 0;
                changed = true;
                Debug.Log("「" + property + ".x」CustomData Reset");
            }
            if (value.y < 0 || value.y >= length)
            {
                value.y = 0;
                changed = true;
                Debug.Log("「" + property + ".y」CustomData Reset");
            }
            if (value.z < 0 || value.z >= length)
            {
                value.z = 0;
                changed = true;
                Debug.Log("「" + property + ".z」CustomData Reset");
            }
            if (value.w < 0 || value.w >= length)
            {
                value.w = 0;
                changed = true;
                Debug.Log("「" + property + ".w」CustomData Reset");
            }
            if (changed)
            {
                mat.SetVector(property + "_Data", value);
            }
            return value;
        }

        /// MARK: VaridateVertexDataInt
        /// <summary>
        /// プロパティがEnumの範囲内かチェック
        /// 範囲外の場合は０に変更
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property"></param>
        /// <returns></returns>
        static int VaridateCustomDataInt(ref Material mat, string property)
        {
            var value = mat.GetInt(property + "_Data");
            var length = Enum.GetValues(typeof(VertexData)).Length;
            if (value < 0 || value >= length)
            {
                value = 0;
                mat.SetInt(property + "_Data", value);
                Debug.Log("「" + property + "」CustomData Reset");
            }
            return value;
        }

        /// MARK: VaridateVertexColorDataInt
        /// <summary>
        /// プロパティがEnumの範囲内かチェック
        /// 範囲外の場合は０に変更
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property"></param>
        /// <returns></returns>
        static int VaridateCustomColorDataInt(ref Material mat, string property)
        {
            var value = mat.GetInt(property + "_Data");
            var length = Enum.GetValues(typeof(VertexColorData)).Length;
            if (value < 0 || value >= length)
            {
                value = 0;
                mat.SetInt(property + "_Data", value);
                Debug.Log("「" + property + "」CustomData Reset");
            }
            return value;
        }

        /// MARK: VaridateCanvasVertexDataVector
        /// <summary>
        /// プロパティがEnumの範囲内かチェック
        /// 範囲外の場合は０に変更
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property"></param>
        /// <returns></returns>
        static Vector4 VaridateCanvasCustomDataVector(ref Material mat, string property)
        {
            var value = mat.GetVector(property + "_Data");
            var length = Enum.GetValues(typeof(CanvasVertexData)).Length;
            var changed = false;
            if (value.x < 0 || value.x >= length)
            {
                value.x = 0;
                changed = true;
                Debug.Log("「" + property + ".x」CustomData Reset");
            }
            if (value.y < 0 || value.y >= length)
            {
                value.y = 0;
                changed = true;
                Debug.Log("「" + property + ".y」CustomData Reset");
            }
            if (value.z < 0 || value.z >= length)
            {
                value.z = 0;
                changed = true;
                Debug.Log("「" + property + ".z」CustomData Reset");
            }
            if (value.w < 0 || value.w >= length)
            {
                value.w = 0;
                changed = true;
                Debug.Log("「" + property + ".w」CustomData Reset");
            }
            if (changed)
            {
                mat.SetVector(property + "_Data", value);
            }
            return value;
        }


        /// MARK: VaridateCanvasVertexDataInt
        /// <summary>
        /// プロパティがEnumの範囲内かチェック
        /// 範囲外の場合は０に変更
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property"></param>
        /// <returns></returns>
        static int VaridateCanvasCustomDataInt(ref Material mat, string property)
        {
            var value = mat.GetInt(property + "_Data");
            var length = Enum.GetValues(typeof(CanvasVertexData)).Length;
            if (value < 0 || value >= length)
            {
                value = 0;
                mat.SetInt(property + "_Data", value);
                Debug.Log("「" + property + "」CustomData Reset");
            }
            return value;
        }

        /// MARK: VaridateCanvasVertexColorDataInt
        /// <summary>
        /// プロパティがEnumの範囲内かチェック
        /// 範囲外の場合は０に変更
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property"></param>
        /// <returns></returns>
        static int VaridateCanvasCustomColorDataInt(ref Material mat, string property)
        {
            var value = mat.GetInt(property + "_Data");
            var length = Enum.GetValues(typeof(CanvasVertexColorData)).Length;
            if (value < 0 || value >= length)
            {
                value = 0;
                mat.SetInt(property + "_Data", value);
                Debug.Log("「" + property + "」CustomData Reset");
            }
            return value;
        }

        /// MARK: VaridateCanvasVertexColorDataInt
        /// <summary>
        /// プロパティがoption配列の範囲内かチェック
        /// 範囲外の場合は０に変更
        /// </summary>
        /// <param name="mat"></param>
        /// <param name="property"></param>
        /// <returns></returns>
        public static int VaridateArrayIndex(ref Material mat, string property, string[] option)
        {
            var value = mat.GetInt(property);
            var length = option.Length;
            if (value < 0 || value >= length)
            {
                value = 0;
                mat.SetInt(property, value);
                Debug.Log("「" + property + "」ArrayIndex Reset");
            }
            return value;
        }

        public static string VertexDataToFloatCode(Material mat, string prop, bool isCanvas, RefactOption refactOption)
        {
            var vertexData = mat.GetInt(prop + "_Data");
            var property = prop;
            var fixedValue = mat.GetFloat(prop).ToString(CultureInfo.InvariantCulture);

            if (isCanvas)
            {
                if (refactOption.HasFlag(RefactOption.PropertiesToFixedValue))
                {
                    return CanvasVertexDataToCode(vertexData, fixedValue);
                }
                else
                {
                    return CanvasVertexDataToCode(vertexData, property);
                }
            }
            else
            {
                if (refactOption.HasFlag(RefactOption.PropertiesToFixedValue))
                {
                    return VertexDataToCode(vertexData, fixedValue);
                }
                else
                {
                    return VertexDataToCode(vertexData, property);
                }
            }
        }

        public static string VertexDataToVectorCode(Material mat, string prop, int index, bool isCanvas, RefactOption refactOption)
        {
            var vertexData = 0;
            var property = "";
            var fixedValue = "";
            switch (index)
            {
                case 0:
                    vertexData = (int)mat.GetVector(prop + "_Data").x;
                    property = prop + ".x";
                    fixedValue = mat.GetVector(prop).x.ToString(CultureInfo.InvariantCulture);
                    break;
                case 1:
                    vertexData = (int)mat.GetVector(prop + "_Data").y;
                    property = prop + ".y";
                    fixedValue = mat.GetVector(prop).y.ToString(CultureInfo.InvariantCulture);
                    break;
                case 2:
                    vertexData = (int)mat.GetVector(prop + "_Data").z;
                    property = prop + ".z";
                    fixedValue = mat.GetVector(prop).z.ToString(CultureInfo.InvariantCulture);
                    break;
                case 3:
                    vertexData = (int)mat.GetVector(prop + "_Data").w;
                    property = prop + ".w";
                    fixedValue = mat.GetVector(prop).w.ToString(CultureInfo.InvariantCulture);
                    break;
            }
            if (isCanvas)
            {
                if (refactOption.HasFlag(RefactOption.PropertiesToFixedValue))
                {
                    return CanvasVertexDataToCode(vertexData, fixedValue);
                }
                else
                {
                    return CanvasVertexDataToCode(vertexData, property);
                }
            }
            else
            {
                if (refactOption.HasFlag(RefactOption.PropertiesToFixedValue))
                {
                    return VertexDataToCode(vertexData, fixedValue);
                }
                else
                {
                    return VertexDataToCode(vertexData, property);
                }
            }
        }

        public static string VertexDataToColorCode(Material mat, string prop, bool isLinear, bool isCanvas, RefactOption refactOption)
        {
            var vertexData = mat.GetInt(prop + "_Data");
            var property = prop;
            var color = isLinear ? mat.GetColor(prop).linear : mat.GetColor(prop);
            var fixedValue = string.Format(CultureInfo.InvariantCulture, "half4({0:F3}, {1:F3}, {2:F3}, {3:F3})", color.r, color.g, color.b, color.a);

            if (isCanvas)
            {
                if (refactOption.HasFlag(RefactOption.PropertiesToFixedValue))
                {
                    return CanvasVertexColorDataToCode(vertexData, fixedValue);
                }
                else
                {
                    return CanvasVertexColorDataToCode(vertexData, property);
                }
            }
            else
            {
                if (refactOption.HasFlag(RefactOption.PropertiesToFixedValue))
                {
                    return VertexColorDataToCode(vertexData, fixedValue);
                }
                else
                {
                    return VertexColorDataToCode(vertexData, property);
                }
            }
        }

        static string VertexDataToCode(int vertexData, string prop)
        {
            switch (vertexData)
            {
                case (int)VertexData.Input:
                    return prop;
                case (int)VertexData.TEXCOORD1X:
                    return "texCoord1.x";
                case (int)VertexData.TEXCOORD1Y:
                    return "texCoord1.y";
                case (int)VertexData.TEXCOORD1Z:
                    return "texCoord1.z";
                case (int)VertexData.TEXCOORD1W:
                    return "texCoord1.w";
                case (int)VertexData.TEXCOORD2X:
                    return "texCoord2.x";
                case (int)VertexData.TEXCOORD2Y:
                    return "texCoord2.y";
                case (int)VertexData.TEXCOORD2Z:
                    return "texCoord2.z";
                case (int)VertexData.TEXCOORD2W:
                    return "texCoord2.w";
                case (int)VertexData.VertexColorR:
                    return "vertexColor.r";
                case (int)VertexData.VertexColorG:
                    return "vertexColor.g";
                case (int)VertexData.VertexColorB:
                    return "vertexColor.b";
                case (int)VertexData.VertexColorA:
                    return "vertexColor.a";
                case (int)VertexData.TimeX:
                    return "time.x";
                case (int)VertexData.TimeY:
                    return "time.y";
                case (int)VertexData.TimeZ:
                    return "time.z";
                case (int)VertexData.TimeW:
                    return "time.w";
                case (int)VertexData.MinusTimeX:
                    return "-time.x";
                case (int)VertexData.MinusTimeY:
                    return "-time.y";
                case (int)VertexData.MinusTimeZ:
                    return "-time.z";
                case (int)VertexData.MinusTimeW:
                    return "-time.w";
                case (int)VertexData.TimeMapX:
                    return "timeMap.x";
                case (int)VertexData.TimeMapY:
                    return "timeMap.y";
                case (int)VertexData.TimeMapZ:
                    return "timeMap.z";
                case (int)VertexData.TimeMapW:
                    return "timeMap.w";
                default:
                    return prop;
            }
        }

        static string CanvasVertexDataToCode(int vertexData, string prop)
        {
            switch (vertexData)
            {
                case (int)CanvasVertexData.Input:
                    return prop;
                case (int)CanvasVertexData.TEXCOORD2X:
                    return "texCoord2.x";
                case (int)CanvasVertexData.TEXCOORD2Y:
                    return "texCoord2.y";
                case (int)CanvasVertexData.TEXCOORD3X:
                    return "texCoord3.x";
                case (int)CanvasVertexData.TEXCOORD3Y:
                    return "texCoord3.y";
                case (int)CanvasVertexData.VertexColorR:
                    return "vertexColor.r";
                case (int)CanvasVertexData.VertexColorG:
                    return "vertexColor.g";
                case (int)CanvasVertexData.VertexColorB:
                    return "vertexColor.b";
                case (int)CanvasVertexData.VertexColorA:
                    return "vertexColor.a";
                case (int)CanvasVertexData.TimeX:
                    return "time.x";
                case (int)CanvasVertexData.TimeY:
                    return "time.y";
                case (int)CanvasVertexData.TimeZ:
                    return "time.z";
                case (int)CanvasVertexData.TimeW:
                    return "time.w";
                case (int)CanvasVertexData.MinusTimeX:
                    return "-time.x";
                case (int)CanvasVertexData.MinusTimeY:
                    return "-time.y";
                case (int)CanvasVertexData.MinusTimeZ:
                    return "-time.z";
                case (int)CanvasVertexData.MinusTimeW:
                    return "-time.w";
                case (int)CanvasVertexData.TimeMapX:
                    return "timeMap.x";
                case (int)CanvasVertexData.TimeMapY:
                    return "timeMap.y";
                case (int)CanvasVertexData.TimeMapZ:
                    return "timeMap.z";
                case (int)CanvasVertexData.TimeMapW:
                    return "timeMap.w";
                default:
                    return prop;
            }
        }

        static string VertexColorDataToCode(int vertexColorData, string prop)
        {
            switch (vertexColorData)
            {
                case (int)VertexColorData.Input:
                    return prop;
                case (int)VertexColorData.TEXCOORD1:
                    return "texCoord1";
                case (int)VertexColorData.TEXCOORD2:
                    return "texCoord2";
                case (int)VertexColorData.VertexColor:
                    return "vertexColor";
                default:
                    return prop;
            }
        }

        static string CanvasVertexColorDataToCode(int vertexColorData, string prop)
        {
            switch (vertexColorData)
            {
                case (int)CanvasVertexColorData.Input:
                    return prop;
                case (int)CanvasVertexColorData.TEXCOORD2:
                    return "texCoord2.xyxy";
                case (int)CanvasVertexColorData.TEXCOORD3:
                    return "texCoord3.xyxy";
                case (int)CanvasVertexColorData.VertexColor:
                    return "vertexColor";
                default:
                    return prop;
            }
        }


    }
}
