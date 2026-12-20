using System.Collections.Generic;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Procedurally builds a smooth curved 8-wire (2x4 PCIe 8-pin) sleeved power cable bundle
    /// with cable combs and a motherboard-tray rubber grommet. Built on enable with zero colliders.
    /// </summary>
    public class VRCurvedCableBundle : MonoBehaviour
    {
        [Header("Spline Control Points (Local Space)")]
        [SerializeField] private Vector3[] controlPoints = new Vector3[]
        {
            new Vector3(0.00f,  0.62f, 0.00f),
            new Vector3(0.00f,  1.35f, 0.04f),
            new Vector3(0.00f,  1.52f, 0.95f),
            new Vector3(0.00f,  0.45f, 1.48f),
            new Vector3(0.00f, -4.60f, 1.38f),
            new Vector3(0.00f, -9.88f, 1.32f)
        };

        [Header("Bundle Geometry")]
        [SerializeField] private int splineSamples = 28;
        [SerializeField] private int radialSides = 8;
        [SerializeField] private float wireRadius = 0.042f;
        [SerializeField] private Color cableColor = new Color(0.10f, 0.10f, 0.12f, 1f);
        [SerializeField] private Color combColor = new Color(0.20f, 0.22f, 0.26f, 1f);
        [SerializeField] private Color grommetColor = new Color(0.06f, 0.06f, 0.07f, 1f);

        private bool _built;
        private Mesh _generatedMesh;
        private Material _cableMaterial;
        private Material _combMaterial;
        private Material _grommetMaterial;

        private void OnEnable()
        {
            EnsureBuilt();
        }

        private void OnDestroy()
        {
            if (_generatedMesh != null)
            {
                if (Application.isPlaying) Destroy(_generatedMesh);
                else DestroyImmediate(_generatedMesh);
            }
            DestroyMat(_cableMaterial);
            DestroyMat(_combMaterial);
            DestroyMat(_grommetMaterial);
        }

        public void EnsureBuilt()
        {
            if (_built) return;
            if (controlPoints == null || controlPoints.Length < 2) return;

            int samples = Mathf.Max(8, splineSamples);
            int sides = Mathf.Max(5, radialSides);
            int ringCount = samples + 1;

            Vector3[] centers = new Vector3[ringCount];
            Vector3[] tangents = new Vector3[ringCount];
            Vector3[] normals = new Vector3[ringCount];
            Vector3[] sidesVec = new Vector3[ringCount];

            for (int i = 0; i < ringCount; i++)
            {
                float u = i / (float)samples;
                centers[i] = EvaluateCatmullRom(controlPoints, u);
            }

            Vector3 fallbackSide = Vector3.right;
            for (int i = 0; i < ringCount; i++)
            {
                Vector3 tan;
                if (i == 0) tan = centers[1] - centers[0];
                else if (i == ringCount - 1) tan = centers[ringCount - 1] - centers[ringCount - 2];
                else tan = centers[i + 1] - centers[i - 1];

                if (tan.sqrMagnitude < 0.000001f) tan = Vector3.down;
                tan.Normalize();
                tangents[i] = tan;

                Vector3 side = fallbackSide - tan * Vector3.Dot(fallbackSide, tan);
                if (side.sqrMagnitude < 0.0001f)
                {
                    side = Vector3.Cross(tan, Vector3.forward);
                }
                side.Normalize();
                sidesVec[i] = side;
                normals[i] = Vector3.Cross(tan, side).normalized;
            }

            float[] colOffsets = new float[] { -0.27f, -0.09f, 0.09f, 0.27f };
            float[] rowOffsets = new float[] { -0.09f, 0.09f };

            int vertsPerWire = ringCount * sides;
            int wireCount = colOffsets.Length * rowOffsets.Length;
            var vertices = new List<Vector3>(wireCount * vertsPerWire);
            var meshNormals = new List<Vector3>(wireCount * vertsPerWire);
            var uvs = new List<Vector2>(wireCount * vertsPerWire);
            var triangles = new List<int>(wireCount * samples * sides * 6);

            for (int row = 0; row < rowOffsets.Length; row++)
            {
                for (int col = 0; col < colOffsets.Length; col++)
                {
                    int wireBase = vertices.Count;
                    float ox = colOffsets[col];
                    float on = rowOffsets[row];

                    for (int i = 0; i < ringCount; i++)
                    {
                        float vCoord = i / (float)samples;
                        Vector3 wireCenter = centers[i] + sidesVec[i] * ox + normals[i] * on;

                        for (int s = 0; s < sides; s++)
                        {
                            float angle = (s / (float)sides) * Mathf.PI * 2f;
                            float cos = Mathf.Cos(angle);
                            float sin = Mathf.Sin(angle);
                            Vector3 dir = sidesVec[i] * cos + normals[i] * sin;

                            vertices.Add(wireCenter + dir * wireRadius);
                            meshNormals.Add(dir.normalized);
                            uvs.Add(new Vector2(s / (float)sides, vCoord * 4f));
                        }
                    }

                    for (int i = 0; i < samples; i++)
                    {
                        int ringA = wireBase + i * sides;
                        int ringB = wireBase + (i + 1) * sides;
                        for (int s = 0; s < sides; s++)
                        {
                            int sNext = (s + 1) % sides;
                            int a0 = ringA + s;
                            int a1 = ringA + sNext;
                            int b0 = ringB + s;
                            int b1 = ringB + sNext;

                            triangles.Add(a0);
                            triangles.Add(b0);
                            triangles.Add(a1);

                            triangles.Add(a1);
                            triangles.Add(b0);
                            triangles.Add(b1);
                        }
                    }
                }
            }

            _generatedMesh = new Mesh
            {
                name = "GPU_8Pin_Curved_Cable_Mesh"
            };
            _generatedMesh.SetVertices(vertices);
            _generatedMesh.SetNormals(meshNormals);
            _generatedMesh.SetUVs(0, uvs);
            _generatedMesh.SetTriangles(triangles, 0);
            _generatedMesh.RecalculateBounds();

            var mf = GetComponent<MeshFilter>();
            if (mf == null) mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = _generatedMesh;

            var mr = GetComponent<MeshRenderer>();
            if (mr == null) mr = gameObject.AddComponent<MeshRenderer>();
            _cableMaterial = CreateLitMaterial("GPU_8Pin_Sleeved_Cable_Mat", cableColor, 0.35f, 0.05f);
            mr.sharedMaterial = _cableMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;

            _combMaterial = CreateLitMaterial("GPU_8Pin_Cable_Comb_Mat", combColor, 0.30f, 0.25f);
            _grommetMaterial = CreateLitMaterial("GPU_8Pin_Cable_Grommet_Mat", grommetColor, 0.22f, 0.05f);

            BuildCableComb("Cable_Comb_0", 0.24f, centers, tangents, normals);
            BuildCableComb("Cable_Comb_1", 0.65f, centers, tangents, normals);
            BuildGrommet("Cable_Grommet", centers[ringCount - 1]);

            _built = true;
        }

        private void BuildCableComb(string combName, float t, Vector3[] centers, Vector3[] tangents, Vector3[] normals)
        {
            Transform existing = transform.Find(combName);
            GameObject comb;
            if (existing != null)
            {
                comb = existing.gameObject;
            }
            else
            {
                comb = GameObject.CreatePrimitive(PrimitiveType.Cube);
                comb.name = combName;
                comb.transform.SetParent(transform, false);
            }

            StripColliders(comb);

            int idx = Mathf.Clamp(Mathf.RoundToInt(t * (centers.Length - 1)), 0, centers.Length - 1);
            comb.transform.localPosition = centers[idx];
            comb.transform.localRotation = Quaternion.LookRotation(tangents[idx], normals[idx]);
            comb.transform.localScale = new Vector3(0.68f, 0.28f, 0.08f);

            var r = comb.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = _combMaterial;
        }

        private void BuildGrommet(string grommetName, Vector3 endLocalPos)
        {
            Transform existing = transform.Find(grommetName);
            GameObject grommet;
            if (existing != null)
            {
                grommet = existing.gameObject;
            }
            else
            {
                grommet = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                grommet.name = grommetName;
                grommet.transform.SetParent(transform, false);
            }

            StripColliders(grommet);

            grommet.transform.localPosition = endLocalPos;
            grommet.transform.localRotation = Quaternion.identity;
            grommet.transform.localScale = new Vector3(0.95f, 0.06f, 0.60f);

            var r = grommet.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = _grommetMaterial;
        }

        private static void StripColliders(GameObject go)
        {
            var cols = go.GetComponents<Collider>();
            for (int i = 0; i < cols.Length; i++)
            {
                cols[i].enabled = false;
                if (Application.isPlaying) Destroy(cols[i]);
                else DestroyImmediate(cols[i]);
            }
        }

        private static Material CreateLitMaterial(string matName, Color color, float smoothness, float metallic)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { name = matName };
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            return mat;
        }

        private static void DestroyMat(Material mat)
        {
            if (mat == null) return;
            if (Application.isPlaying) Destroy(mat);
            else DestroyImmediate(mat);
        }

        private static Vector3 EvaluateCatmullRom(Vector3[] pts, float u)
        {
            int n = pts.Length;
            float scaled = Mathf.Clamp01(u) * (n - 1);
            int i = Mathf.Min(Mathf.FloorToInt(scaled), n - 2);
            float t = scaled - i;

            Vector3 p0 = pts[Mathf.Max(i - 1, 0)];
            Vector3 p1 = pts[i];
            Vector3 p2 = pts[i + 1];
            Vector3 p3 = pts[Mathf.Min(i + 2, n - 1)];

            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }
    }
}
