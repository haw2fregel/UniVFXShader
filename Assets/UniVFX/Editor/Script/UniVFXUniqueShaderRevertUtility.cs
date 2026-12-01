using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UniVFX.Editor
{
    internal static class UniVFXUniqueShaderRevertUtility
    {
        private const string RevertConfirmSuppressConfigKey = "UniVFX.SuppressRevertUniqueShaderConfirm";

        internal static bool TryRevertToBaseShader(Material material, string baseShaderName)
        {
            if (material == null)
            {
                return false;
            }

            if (material.isVariant)
            {
                Debug.LogWarning(
                    "[UniVFX] Material Variant のシェーダーは直接変更できません。親マテリアルから汎用シェーダーに戻してください。",
                    material);
                return false;
            }

            var baseShader = Shader.Find(baseShaderName);
            if (baseShader == null)
            {
                Debug.LogWarning(
                    $"[UniVFX] 汎用シェーダー '{baseShaderName}' が見つからないため、シェーダーを戻せませんでした。",
                    material);
                return false;
            }

            if (!ConfirmRevert())
            {
                return false;
            }

            var currentShader = material.shader;
            var shaderPath = currentShader != null ? AssetDatabase.GetAssetPath(currentShader) : string.Empty;
            var canDeleteShaderAsset = CanDeleteShaderAsset(currentShader, baseShader, shaderPath);
            var hasOtherReferences =
                canDeleteShaderAsset &&
                HasOtherMaterialReferences(currentShader, material);
            var shouldDeleteShaderAsset = canDeleteShaderAsset && !hasOtherReferences;

            if (!shouldDeleteShaderAsset)
            {
                Undo.RecordObject(material, "UniVFX Revert Shader");
            }

            material.shader = baseShader;
            EditorUtility.SetDirty(material);

            if (!canDeleteShaderAsset)
            {
                return true;
            }

            if (hasOtherReferences)
            {
                Debug.LogWarning(
                    $"[UniVFX] 専用シェーダー '{shaderPath}' は他のマテリアルから参照されているため削除しませんでした。",
                    currentShader);
                return true;
            }

            if (!AssetDatabase.MoveAssetToTrash(shaderPath))
            {
                Debug.LogWarning(
                    $"[UniVFX] 専用シェーダー '{shaderPath}' のゴミ箱への移動に失敗しました。",
                    currentShader);
            }

            return true;
        }

        internal static bool HasOtherMaterialReferences(Shader targetShader, Material excludeMaterial)
        {
            if (targetShader == null)
            {
                return false;
            }

            var materialGuids = AssetDatabase.FindAssets("t:Material");
            var checkedPaths = new HashSet<string>();

            foreach (var guid in materialGuids)
            {
                var assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(assetPath) || !checkedPaths.Add(assetPath))
                {
                    continue;
                }

                var assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
                if (assets == null)
                {
                    continue;
                }

                foreach (var asset in assets)
                {
                    if (asset is Material otherMaterial &&
                        IsOtherShaderOwner(otherMaterial, targetShader, excludeMaterial))
                    {
                        return true;
                    }
                }
            }

            var loadedMaterials = Resources.FindObjectsOfTypeAll<Material>();
            foreach (var otherMaterial in loadedMaterials)
            {
                if (otherMaterial != null &&
                    (otherMaterial.hideFlags & HideFlags.DontSave) == 0 &&
                    IsOtherShaderOwner(otherMaterial, targetShader, excludeMaterial))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsOtherShaderOwner(Material otherMaterial, Shader targetShader, Material excludeMaterial)
        {
            if (otherMaterial == excludeMaterial)
            {
                return false;
            }

            // 親を持つ Material Variant は親マテリアルのシェーダーへ追従するため、親側の判定に委ねる
            if (otherMaterial.isVariant && otherMaterial.parent != null)
            {
                return false;
            }

            return otherMaterial.shader == targetShader;
        }

        private static bool CanDeleteShaderAsset(Shader currentShader, Shader baseShader, string shaderPath)
        {
            if (currentShader == null || currentShader == baseShader)
            {
                return false;
            }

            if (string.IsNullOrEmpty(shaderPath))
            {
                return false;
            }

            if (!shaderPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!shaderPath.EndsWith(".shader", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!AssetDatabase.IsMainAsset(currentShader))
            {
                return false;
            }

            return UniVFXUniqueShaderPathUtility.IsGeneratedUniqueShaderFile(shaderPath);
        }

        [MenuItem("Tools/UniVFX/Reset Revert Confirm Dialog")]
        private static void ResetRevertConfirmDialog()
        {
            EditorUserSettings.SetConfigValue(RevertConfirmSuppressConfigKey, string.Empty);
            Debug.Log("[UniVFX] 汎用シェーダーへ戻す際の確認ダイアログを再表示するようにリセットしました。");
        }

        private static bool ConfirmRevert()
        {
            if (string.Equals(
                    EditorUserSettings.GetConfigValue(RevertConfirmSuppressConfigKey),
                    "true",
                    StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // Windows では左から ok / alt / cancel の順で配置される
            var choice = EditorUtility.DisplayDialogComplex(
                title: "汎用シェーダーに戻す",
                message: "汎用シェーダーに戻します。\n\n未使用の専用シェーダーはゴミ箱へ移動されます。\n（Unity の Undo では復元できません）",
                ok: "今後表示しない",
                cancel: "キャンセル",
                alt: "続行");

            if (choice == 0)
            {
                EditorUserSettings.SetConfigValue(RevertConfirmSuppressConfigKey, "true");
                return true;
            }

            return choice == 2;
        }
    }
}
