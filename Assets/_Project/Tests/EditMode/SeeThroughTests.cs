using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VampireSpawn.Game;

namespace VampireSpawn.Tests
{
    public class SeeThroughTests
    {
        [TestCase(2), TestCase(6)]
        public void ChapelPillarsKeepTheirTransparentVinesOverSolidStone(int col)
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
            var pillar = Object.Instantiate(art.Dressing("s3").transform.Find($"Props/Wall {col},11"));
            try
            {
                var vines = pillar.Find("SM_Env_Vine_Pillar_Ornate_Rounded_01").GetComponent<MeshRenderer>();
                var stone = pillar.Find("SM_Bld_Pillar_04").GetComponent<MeshRenderer>();
                var original = vines.sharedMaterial;
                SeeThrough.Swap(pillar.gameObject);
                var overlay = vines.sharedMaterial;
                Assert.AreEqual("VampireSpawn/SeeThroughLit", overlay.shader.name);
                Assert.AreEqual(original.GetTexture("_Albedo_Map"), overlay.GetTexture("_BaseMap"));
                Assert.AreEqual(original.renderQueue, overlay.renderQueue);
                Assert.IsTrue(overlay.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
                Assert.IsFalse(overlay.IsKeywordEnabled("_ALPHATEST_ON"));
                foreach (var key in new[] { "_Surface", "_SrcBlend", "_DstBlend", "_ZWrite", "_Cull" })
                    Assert.AreEqual(original.GetFloat(key), overlay.GetFloat(key), key);
                Assert.AreEqual(original.GetShaderPassEnabled("ShadowCaster"), overlay.GetShaderPassEnabled("ShadowCaster"));
                Assert.AreEqual(overlay.shader, stone.sharedMaterial.shader);
                Assert.AreEqual(0f, stone.sharedMaterial.GetFloat("_Surface"));
                Assert.AreEqual(1f, stone.sharedMaterial.GetFloat("_ZWrite"));
            }
            finally { Object.DestroyImmediate(pillar.gameObject); }
        }
    }
}
