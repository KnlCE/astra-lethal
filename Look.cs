using System.Collections.Generic;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// The look of an item, for her hand (the SDK's <c>HoldItem</c>): its meshes and materials, nothing
    /// else. No game script, collider, rigidbody or network object, and nothing of the item is run to
    /// make it (no <c>Instantiate</c> of the item): a skinned mesh is baked as it looks now. Nobody else
    /// sees it, and nothing in the world touches it.
    /// </summary>
    static class Look
    {
        /// <summary>A look of <paramref name="item"/>, inactive (the foundation shows it), or null when it
        /// has no mesh to show.</summary>
        public static GameObject Of(Component item, List<Mesh> baked)
        {
            if (item == null) return null;
            var src = item.transform;
            var root = new GameObject("Astra's hand: " + item.name);
            root.SetActive(false);
            root.transform.localScale = src.lossyScale;
            int parts = 0;
            foreach (var mr in src.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (Skip(mr)) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Add(root, src, mr.transform, mf.sharedMesh, mr);
                parts++;
            }
            foreach (var sr in src.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (Skip(sr) || sr.sharedMesh == null) continue;
                var mesh = new Mesh();
                sr.BakeMesh(mesh);
                baked.Add(mesh);
                Add(root, src, sr.transform, mesh, sr);
                parts++;
            }
            if (parts > 0) return root;
            Object.Destroy(root);
            return null;
        }

        /// <summary>The middle of a look's meshes, in its root's own frame before the root's scale.</summary>
        public static Vector3 Centre(GameObject root)
        {
            bool any = false;
            Bounds all = default;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var t = mf.transform;
                var b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = t.localPosition + t.localRotation * Vector3.Scale(t.localScale, corner);
                    if (!any) { all = new Bounds(p, Vector3.zero); any = true; }
                    else all.Encapsulate(p);
                }
            }
            return any ? all.center : Vector3.zero;
        }

        // The meshes the game itself leaves alone when it hides or shows an item (EnableItemMeshes).
        static bool Skip(Renderer r) => !r.enabled || !r.gameObject.activeInHierarchy
            || r.gameObject.CompareTag("DoNotSet") || r.gameObject.CompareTag("InteractTrigger");

        static void Add(GameObject root, Transform src, Transform t, Mesh mesh, Renderer from)
        {
            var part = new GameObject(t.name);
            part.layer = t.gameObject.layer;
            part.transform.SetParent(root.transform, false);
            part.transform.localPosition = src.InverseTransformPoint(t.position);
            part.transform.localRotation = Quaternion.Inverse(src.rotation) * t.rotation;
            var s = src.lossyScale;
            var ts = t.lossyScale;
            part.transform.localScale = new Vector3(Div(ts.x, s.x), Div(ts.y, s.y), Div(ts.z, s.z));
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = part.AddComponent<MeshRenderer>();
            r.sharedMaterials = from.sharedMaterials;
            r.shadowCastingMode = from.shadowCastingMode;
            r.receiveShadows = from.receiveShadows;
        }

        static float Div(float a, float b) => Mathf.Abs(b) < 1e-6f ? a : a / b;
    }
}
