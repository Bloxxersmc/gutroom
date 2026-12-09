using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Gutroom.VR
{
    /// <summary>
    /// Side-by-side stereo for a phone headset. Each eye renders to a texture through an off-axis frustum; the main
    /// camera then draws both onto the screen through a barrel-distortion mesh that cancels the lens's pincushion
    /// (Cardboard's model: a point at tan-angle r on the screen is seen at r(1 + k1 r^2 + k2 r^4)).
    /// The gyro turns the head; touch or a gamepad walks.
    /// </summary>
    public class VRRig : MonoBehaviour
    {
        public const int CompositeLayer = 31;
        public Camera left, right;
        PlayerController pl;
        RenderTexture rtL, rtR;
        GameObject meshL, meshR;
        Material blit;
        int savedMask;
        float savedFov;
        bool savedOrtho;

        // head tracking
        public Quaternion head = Quaternion.identity;   // world orientation of the head
        float yawOffset;
        bool haveGyro, centred;
        float lastTap, touchStart;
        public Vector2 move;
        public static float SimYaw, SimPitch;            // PC: mouse drives the head

        void Awake() => pl = GetComponent<PlayerController>();

        public void Rebuild()
        {
            Teardown();
            var main = pl.cam;
            savedMask = main.cullingMask; savedFov = main.fieldOfView; savedOrtho = main.orthographic;

            float scale = PhoneQuality.EyeScale;
            int ew = Mathf.Max(256, (int)(Screen.width * 0.5f * scale)), eh = Mathf.Max(256, (int)(Screen.height * scale));
            rtL = NewRT(ew, eh, "eyeL"); rtR = NewRT(ew, eh, "eyeR");
            left = Eye("EyeL", -0.5f * VRMode.Ipd, rtL, main);
            right = Eye("EyeR", 0.5f * VRMode.Ipd, rtR, main);

            // the main camera becomes the compositor: it only sees the two distortion meshes
            main.cullingMask = 1 << CompositeLayer;
            main.orthographic = true;
            main.orthographicSize = 1f;
            main.clearFlags = CameraClearFlags.SolidColor;
            main.backgroundColor = Color.black;
            var md = main.GetUniversalAdditionalCameraData();
            md.renderPostProcessing = false;
            md.antialiasing = AntialiasingMode.None;
            md.renderShadows = false;

            blit = new Material(Resources.Load<Material>("GutroomMats/Blit"));
            BuildLens(main);
        }

        public void Teardown()
        {
            if (left) Destroy(left.gameObject);
            if (right) Destroy(right.gameObject);
            if (meshL) Destroy(meshL);
            if (meshR) Destroy(meshR);
            if (rtL) { rtL.Release(); Destroy(rtL); }
            if (rtR) { rtR.Release(); Destroy(rtR); }
            if (pl && pl.cam && savedMask != 0)
            {
                pl.cam.cullingMask = savedMask; pl.cam.fieldOfView = savedFov; pl.cam.orthographic = savedOrtho;
                var md = pl.cam.GetUniversalAdditionalCameraData();
                md.renderPostProcessing = true; md.renderShadows = true;
                md.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                savedMask = 0;
            }
        }

        void OnDestroy() => Teardown();

        static RenderTexture NewRT(int w, int h, string name)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.DefaultHDR) { name = name, antiAliasing = PhoneQuality.Msaa, useMipMap = false };
            rt.Create();
            return rt;
        }

        Camera Eye(string name, float x, RenderTexture rt, Camera main)
        {
            var go = new GameObject(name);
            go.transform.SetParent(main.transform, false);
            go.transform.localPosition = new Vector3(x, 0, 0);
            var c = go.AddComponent<Camera>();
            c.nearClipPlane = main.nearClipPlane; c.farClipPlane = main.farClipPlane;
            c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = Color.black;
            c.cullingMask = savedMask & ~(1 << CompositeLayer);
            c.targetTexture = rt;
            c.depth = main.depth - 1;
            var d = c.GetUniversalAdditionalCameraData();
            d.renderPostProcessing = PhoneQuality.Post;
            d.stopNaN = true;
            d.antialiasing = PhoneQuality.Msaa > 1 ? AntialiasingMode.None : AntialiasingMode.FastApproximateAntialiasing;
            d.renderShadows = PhoneQuality.Shadows;
            return c;
        }

        /// <summary>Screen size in metres (falls back to a typical 6.5" phone when the dpi is unknown).</summary>
        static Vector2 ScreenMetres()
        {
            float dpi = Screen.dpi > 50 ? Screen.dpi : 400f;
            var m = new Vector2(Screen.width / dpi * 0.0254f, Screen.height / dpi * 0.0254f);
            if (VRMode.Sim || Application.platform != RuntimePlatform.Android) m = new Vector2(0.145f, 0.145f * Screen.height / Screen.width);
            return m;
        }

        void BuildLens(Camera main)
        {
            var sm = ScreenMetres();
            float aspect = (float)Screen.width / Screen.height;
            for (int eye = 0; eye < 2; eye++)
            {
                // lens centre on the screen, metres from the screen centre
                float lx = (eye == 0 ? -0.5f : 0.5f) * VRMode.LensSep;
                float k1 = VRMode.Distort ? VRMode.K1 : 0, k2 = VRMode.Distort ? VRMode.K2 : 0;
                float x0 = eye == 0 ? -0.5f * sm.x : 0, x1 = eye == 0 ? 0 : 0.5f * sm.x;
                float y0 = -0.5f * sm.y, y1 = 0.5f * sm.y;
                const int N = 32;
                var verts = new Vector3[(N + 1) * (N + 1)];
                var tan = new Vector2[verts.Length];
                Vector2 lo = new Vector2(1e9f, 1e9f), hi = new Vector2(-1e9f, -1e9f);
                for (int j = 0; j <= N; j++)
                    for (int i = 0; i <= N; i++)
                    {
                        float sx = Mathf.Lerp(x0, x1, i / (float)N), sy = Mathf.Lerp(y0, y1, j / (float)N);
                        // tan-angle of this screen point through the lens, then the lens's magnification
                        var t = new Vector2(sx - lx, sy) / VRMode.ScreenToLens;
                        float r2 = t.sqrMagnitude;
                        t *= 1f + k1 * r2 + k2 * r2 * r2;
                        t = Vector2.ClampMagnitude(t, 2.2f);
                        int k = j * (N + 1) + i;
                        tan[k] = t;
                        lo = Vector2.Min(lo, t); hi = Vector2.Max(hi, t);
                        // compositor (orthographic, half-height 1) position of this screen point
                        verts[k] = new Vector3(sx / (0.5f * sm.y), sy / (0.5f * sm.y), 0);
                    }
                // never wider than ~65 degrees from the lens axis: nobody can see past it
                lo = Vector2.Max(lo, new Vector2(-2.1f, -2.1f)); hi = Vector2.Min(hi, new Vector2(2.1f, 2.1f));
                var uv = new Vector2[verts.Length];
                for (int k = 0; k < verts.Length; k++) uv[k] = new Vector2(Mathf.InverseLerp(lo.x, hi.x, tan[k].x), Mathf.InverseLerp(lo.y, hi.y, tan[k].y));
                var tris = new int[N * N * 6];
                int ti = 0;
                for (int j = 0; j < N; j++)
                    for (int i = 0; i < N; i++)
                    {
                        int a = j * (N + 1) + i;
                        tris[ti++] = a; tris[ti++] = a + N + 1; tris[ti++] = a + 1;
                        tris[ti++] = a + 1; tris[ti++] = a + N + 1; tris[ti++] = a + N + 2;
                    }
                // the ortho view spans x in [-aspect, aspect]; the physical screen width maps onto that exactly
                float sx2 = aspect / (0.5f * sm.x / (0.5f * sm.y));
                for (int k = 0; k < verts.Length; k++) verts[k].x *= sx2;
                var mesh = new Mesh { name = "lens" + eye, vertices = verts, uv = uv, triangles = tris };
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);

                var go = new GameObject(eye == 0 ? "LensL" : "LensR");
                go.layer = CompositeLayer;
                go.transform.SetParent(main.transform, false);
                go.transform.localPosition = new Vector3(0, 0, 1f);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                var m = new Material(blit);
                bool useL = (eye == 0) != VRMode.SwapEyes;
                m.SetTexture("_BaseMap", useL ? rtL : rtR);
                mr.sharedMaterial = m;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                if (eye == 0) meshL = go; else meshR = go;

                // the eye's frustum covers exactly the tan-angles the lens shows
                var cam = useL ? left : right;
                float n = cam.nearClipPlane;
                cam.projectionMatrix = Matrix4x4.Frustum(lo.x * n, hi.x * n, lo.y * n, hi.y * n, n, cam.farClipPlane);
            }
        }

        // ---------------------------------------------------------------- head + movement
        void Start()
        {
            haveGyro = SystemInfo.supportsGyroscope && !VRMode.Sim;
            if (haveGyro) Input.gyro.enabled = true;
        }

        void LateUpdate()
        {
            Quaternion q;
            if (haveGyro)
            {
                var a = Input.gyro.attitude;
                // device (right-handed, portrait) -> Unity (left-handed, y up), camera looking out of the back
                q = Quaternion.Euler(90, 0, 0) * new Quaternion(a.x, a.y, -a.z, -a.w);
                bool landLeft = Screen.orientation != ScreenOrientation.LandscapeRight;
                q *= Quaternion.Euler(0, 0, (landLeft ? -90 : 90) * (VRMode.InvertRoll ? -1 : 1));
                if (!centred && a != Quaternion.identity) { Recentre(q); centred = true; }
            }
            else
            {
                if (!VRMode.Sim || Cursor.lockState == CursorLockMode.Locked)
                {
                    SimYaw += Input.GetAxisRaw("Mouse X") * 2f;
                    SimPitch = Mathf.Clamp(SimPitch - Input.GetAxisRaw("Mouse Y") * 2f, -85, 85);
                }
                q = Quaternion.Euler(SimPitch, SimYaw, 0);
                if (!centred) { yawOffset = pl.transform.eulerAngles.y; centred = true; }
            }
            head = Quaternion.Euler(0, yawOffset, 0) * q;
            pl.SetHead(head);

            // walk: hold a finger on the screen (or the headset's button), gamepad stick, or WASD on PC
            move = Vector2.zero;
            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                if (t.phase == TouchPhase.Began)
                {
                    if (Time.time - lastTap < 0.35f) { Recentre(q); lastTap = -1; }
                    else lastTap = Time.time;
                    touchStart = Time.time;
                }
                if (Time.time - touchStart > 0.15f) move.y = 1f;
            }
            move += new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical"));
            pl.extMove = Vector2.ClampMagnitude(move, 1f);
        }

        /// <summary>PC test: point the simulated head at a world point.</summary>
        public void SimLook(Vector3 at)
        {
            Vector3 d = at - pl.CamT.position;
            float wantYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            SimYaw = wantYaw - yawOffset;
            SimPitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        }

        /// <summary>Make the direction you are facing now the body's forward.</summary>
        public void Recentre(Quaternion raw)
        {
            float rawYaw = raw.eulerAngles.y;
            yawOffset = pl.transform.eulerAngles.y - rawYaw;
        }
    }
}
