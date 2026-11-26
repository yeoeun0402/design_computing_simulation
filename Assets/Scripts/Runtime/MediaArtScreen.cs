// ARI Unity Lab - MediaArtScreen: 명화를 "움직이는 미디어 아트"로 보여주는 화면
//   잘게 나눈 평면 메쉬의 UV 를 시간에 따라 물결처럼 흔들어 그림이 일렁이게 한다 (셰이더 없이 동작).
//   화면 크기/텍스처는 에디터 메뉴(작품 배치)에서 지정한다.
using UnityEngine;

namespace ARILab
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class MediaArtScreen : MonoBehaviour
    {
        public Vector2 size = new Vector2(1.6f, 0.9f);
        public int columns = 48, rows = 27;
        [Tooltip("물결 세기 (UV 단위)")]
        public float amplitude = 0.012f;
        public float speed = 1.2f;
        public float waveScale = 9f;

        Mesh mesh;
        Vector2[] baseUv, uv;

        void Awake() { Build(); }

        public void Build()
        {
            mesh = new Mesh { name = "MediaArtGrid" };
            int nx = columns + 1, ny = rows + 1;
            var v = new Vector3[nx * ny];
            baseUv = new Vector2[nx * ny];
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    float u = i / (float)columns, w = j / (float)rows;
                    // 앞면이 로컬 -Z 를 향하는 쿼드와 같은 방향 (Unity Quad 규약)
                    v[j * nx + i] = new Vector3((u - 0.5f) * size.x, (w - 0.5f) * size.y, 0f);
                    baseUv[j * nx + i] = new Vector2(u, w);
                }
            var t = new int[columns * rows * 6];
            int k = 0;
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < columns; i++)
                {
                    int a = j * nx + i;
                    t[k++] = a; t[k++] = a + nx; t[k++] = a + 1;
                    t[k++] = a + 1; t[k++] = a + nx; t[k++] = a + nx + 1;
                }
            mesh.vertices = v;
            uv = (Vector2[])baseUv.Clone();
            mesh.uv = uv;
            mesh.triangles = t;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        void Update()
        {
            if (mesh == null || uv == null) return;
            float time = Time.time * speed;
            for (int i = 0; i < uv.Length; i++)
            {
                Vector2 b = baseUv[i];
                float edge = Mathf.Min(Mathf.Min(b.x, 1f - b.x), Mathf.Min(b.y, 1f - b.y));
                float fade = Mathf.Clamp01(edge * 12f);   // 테두리는 고정
                uv[i] = b + fade * amplitude * new Vector2(Mathf.Sin(b.y * waveScale + time), Mathf.Cos(b.x * waveScale * 0.7f + time * 1.3f));
            }
            mesh.uv = uv;
        }
    }
}
