using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.InferenceEngine;
using Unity.Mathematics;
using UnityEngine;

namespace Gutroom.VR
{
    /// <summary>One hand seen by the camera, in the camera's own metric frame (x right, y up, z forward, metres).</summary>
    public class TrackedHand
    {
        public bool present;
        public float score;
        public float handedness;               // landmark model's raw "right hand" probability (crop is mirrored, see Track)
        public readonly Vector3[] cam = new Vector3[21];   // metric landmarks in camera space
        public readonly Vector2[] img = new Vector2[21];   // landmarks in image pixels (y up)
        public float time;                     // Time.time when the frame was captured
        public int id;                         // stays the same while the hand is tracked
        // region of interest for the next frame (image space, y up)
        public float2 roiC; public float roiS; public float roiR;
        public int lost;
    }

    /// <summary>
    /// Two-hand tracking from a single camera with Google's MediaPipe BlazeHand models (Apache 2.0),
    /// run through Unity's Inference Engine. Palm detector finds new hands; each tracked hand's landmarks
    /// give the crop for the next frame (as MediaPipe does), so the detector only runs while a hand is missing.
    /// Depth comes from the metric world landmarks: their bone lengths against the same bones in pixels.
    /// </summary>
    public class HandTracker : MonoBehaviour
    {
        public static HandTracker I;
        public readonly TrackedHand[] hands = { new TrackedHand(), new TrackedHand() };
        public Texture source;                 // camera feed (WebCamTexture) or a test image
        public WebCamTexture webcam;
        public float hfovDeg = 66f;            // horizontal field of view of the camera (typical phone main camera)
        public bool flipX;                     // for mirrored front cameras / odd devices
        public string status = "starting camera...";
        public float fps;
        public int frames;

        const int NumAnchors = 2016, DetIn = 192, LmIn = 224;
        float[,] anchors;
        Worker det, lm;
        Tensor<float> detInput, lmInput;
        bool running;
        int nextId = 1;
        float fpsT; int fpsN;

        // world-landmark bone pairs used to measure the hand's scale (palm + finger roots: rigid-ish)
        static readonly int[] ScaleBones = { 0, 5, 0, 9, 0, 13, 0, 17, 5, 9, 9, 13, 13, 17, 5, 6, 9, 10, 13, 14, 1, 2 };

        public static HandTracker Create(Texture testImage = null)
        {
            var go = new GameObject("HandTracker");
            DontDestroyOnLoad(go);
            var t = go.AddComponent<HandTracker>();
            t.source = testImage;
            return t;
        }

        void Awake() => I = this;

        async void Start()
        {
            try
            {
                anchors = LoadAnchors(Resources.Load<TextAsset>("Hands/hand_anchors").text);
                var backend = SystemInfo.supportsComputeShaders ? BackendType.GPUCompute : BackendType.CPU;
                det = new Worker(ModelLoader.Load(Resources.Load<ModelAsset>("Hands/hand_detector")), backend);
                lm = new Worker(ModelLoader.Load(Resources.Load<ModelAsset>("Hands/hand_landmarks_detector")), backend);
                detInput = new Tensor<float>(new TensorShape(1, DetIn, DetIn, 3));
                lmInput = new Tensor<float>(new TensorShape(1, LmIn, LmIn, 3));
            }
            catch (Exception e) { status = "hand tracking failed to load: " + e.Message; Debug.LogError("[hands] " + e); return; }

            if (!source)
            {
                await StartCamera();
                if (!webcam) return;
            }
            status = "tracking";
            running = true;
            while (running && this)
            {
                try
                {
                    if (webcam && !webcam.didUpdateThisFrame) { await Awaitable.NextFrameAsync(); continue; }
                    await Step(source);
                    frames++; fpsN++;
                    if (Time.realtimeSinceStartup - fpsT > 1f) { fps = fpsN / (Time.realtimeSinceStartup - fpsT); fpsN = 0; fpsT = Time.realtimeSinceStartup; }
                    if (!webcam) await Awaitable.NextFrameAsync();
                }
                catch (OperationCanceledException) { break; }
                catch (Exception e) { Debug.LogError("[hands] " + e); status = "hand tracking error: " + e.Message; await Awaitable.WaitForSecondsAsync(0.5f); }
            }
        }

        async Awaitable StartCamera()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Camera);
                for (int i = 0; i < 600 && !UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera); i++)
                    await Awaitable.WaitForSecondsAsync(0.1f);
            }
#endif
            var devs = WebCamTexture.devices;
            if (devs.Length == 0) { status = "no camera found: hand tracking off"; return; }
            // the back camera looks out of the headset, the same way you do
            string name = devs[0].name;
            foreach (var d in devs) if (!d.isFrontFacing) { name = d.name; break; }
            webcam = new WebCamTexture(name, 640, 480, 30);
            webcam.Play();
            for (int i = 0; i < 100 && webcam.width < 32; i++) await Awaitable.WaitForSecondsAsync(0.1f);
            if (webcam.width < 32) { status = "camera did not start: hand tracking off"; webcam = null; return; }
            source = webcam;
            Debug.Log($"[hands] camera {name} {webcam.width}x{webcam.height} rot {webcam.videoRotationAngle} mirrored {webcam.videoVerticallyMirrored}");
        }

        void OnDestroy()
        {
            running = false;
            det?.Dispose(); lm?.Dispose(); detInput?.Dispose(); lmInput?.Dispose();
            if (webcam) webcam.Stop();
        }

        // ------------------------------------------------------------------ per frame
        async Awaitable Step(Texture tex)
        {
            float t = Time.time;
            int W = tex.width, H = tex.height;
            int tracked = 0;
            foreach (var h in hands) if (h.present) tracked++;

            // find new hands while fewer than two are tracked
            if (tracked < 2)
            {
                var found = await Detect(tex);
                foreach (var f in found)
                {
                    bool dup = false;
                    foreach (var h in hands) if (h.present && math.distance(h.roiC, f.c) < 0.6f * math.max(h.roiS, f.s)) dup = true;
                    if (dup) continue;
                    foreach (var h in hands)
                        if (!h.present) { h.roiC = f.c; h.roiS = f.s; h.roiR = f.r; h.present = true; h.lost = 0; h.id = nextId++; break; }
                }
            }

            foreach (var h in hands)
            {
                if (!h.present) continue;
                bool ok = await Track(tex, h);
                if (ok) { h.time = t; h.lost = 0; }
                else if (++h.lost > 1) h.present = false;
            }

            // two ROIs locked onto the same hand: drop the weaker
            if (hands[0].present && hands[1].present && math.distance(hands[0].roiC, hands[1].roiC) < 0.35f * math.max(hands[0].roiS, hands[1].roiS))
                (hands[0].score < hands[1].score ? hands[0] : hands[1]).present = false;
        }

        struct Cand { public float2 c; public float s, r, score; public float4 box; }

        async Awaitable<List<Cand>> Detect(Texture tex)
        {
            float W = tex.width, H = tex.height;
            float size = Mathf.Max(W, H);
            float scale = size / DetIn;
            // tensor (y down) -> image (y up), letterboxed into a square
            var M = BlazeMath.mul(BlazeMath.Translation(0.5f * (new float2(W, H) + new float2(-size, size))), BlazeMath.Scale(new float2(scale, -scale)));
            SampleImage(tex, detInput, M);
            det.Schedule(detInput);
            var boxesA = (det.PeekOutput(0) as Tensor<float>).ReadbackAndCloneAsync();
            var scoresA = (det.PeekOutput(1) as Tensor<float>).ReadbackAndCloneAsync();
            using var boxes = await boxesA;
            using var scores = await scoresA;
            var sc = scores.DownloadToArray();
            var bx = boxes.DownloadToArray();

            var cands = new List<Cand>();
            for (int i = 0; i < NumAnchors; i++)
            {
                float s = Sigmoid(Mathf.Clamp(sc[i], -100f, 100f));
                if (s < 0.55f) continue;
                int o = i * 18;
                var a = DetIn * new float2(anchors[i, 0], anchors[i, 1]);
                cands.Add(new Cand { score = s, box = new float4(a.x + bx[o], a.y + bx[o + 1], bx[o + 2], bx[o + 3]), c = new float2(i, o) });
            }
            cands.Sort((x, y) => y.score.CompareTo(x.score));
            // non-maximum suppression, keep two
            var keep = new List<Cand>();
            foreach (var c in cands)
            {
                bool clash = false;
                foreach (var k in keep) if (IoU(c.box, k.box) > 0.3f) { clash = true; break; }
                if (clash) continue;
                keep.Add(c);
                if (keep.Count == 2) break;
            }
            var res = new List<Cand>();
            foreach (var k in keep)
            {
                int i = (int)k.c.x, o = (int)k.c.y;
                var a = DetIn * new float2(anchors[i, 0], anchors[i, 1]);
                var centre = a + new float2(bx[o], bx[o + 1]);
                float bsize = math.max(bx[o + 2], bx[o + 3]);
                var kp0 = a + new float2(bx[o + 4], bx[o + 5]);
                var kp2 = a + new float2(bx[o + 8], bx[o + 9]);
                var d = kp2 - kp0;
                var up = d / math.max(1e-5f, math.length(d));
                float rot = 0.5f * Mathf.PI - math.atan2(d.y, d.x);
                centre += 0.5f * bsize * up;
                bsize *= 2.6f;
                res.Add(new Cand { c = BlazeMath.mul(M, centre), s = bsize * scale, r = rot, score = k.score });
            }
            return res;
        }

        /// <summary>Run the landmark model on the hand's crop; update its landmarks and next crop. False when the hand is gone.</summary>
        async Awaitable<bool> Track(Texture tex, TrackedHand h)
        {
            var origin = new float2(0.5f * LmIn, 0.5f * LmIn);
            float s2 = h.roiS / LmIn;
            // crop matrix in image space (see Unity's BlazeHand sample: the two y flips cancel)
            var M2 = BlazeMath.mul(BlazeMath.mul(BlazeMath.Translation(h.roiC), BlazeMath.Scale(new float2(s2, s2))),
                                   BlazeMath.mul(BlazeMath.Rotation(h.roiR), BlazeMath.Translation(-origin)));
            SampleImage(tex, lmInput, M2);
            lm.Schedule(lmInput);
            var lA = (lm.PeekOutput("Identity") as Tensor<float>).ReadbackAndCloneAsync();
            var pA = (lm.PeekOutput("Identity_1") as Tensor<float>).ReadbackAndCloneAsync();
            var hA = (lm.PeekOutput("Identity_2") as Tensor<float>).ReadbackAndCloneAsync();
            var wA = (lm.PeekOutput("Identity_3") as Tensor<float>).ReadbackAndCloneAsync();
            using var L = await lA; using var P = await pA; using var Hd = await hA; using var Wl = await wA;
            float presence = Sigmoid(P[0]);
            // the models' output is already a probability in some exports; accept either
            if (P[0] >= 0 && P[0] <= 1) presence = Mathf.Max(presence, P[0]);
            h.score = presence;
            if (presence < 0.5f) return false;
            h.handedness = Hd[0] >= 0 && Hd[0] <= 1 ? Hd[0] : Sigmoid(Hd[0]);

            float W = tex.width, H = tex.height;
            float zScale = s2;   // landmark z is in crop pixels, like x and y
            var px = new Vector3[21];
            for (int i = 0; i < 21; i++)
            {
                var p = BlazeMath.mul(M2, new float2(L[3 * i], L[3 * i + 1]));
                if (flipX) p.x = W - p.x;
                h.img[i] = new Vector2(p.x, p.y);
                px[i] = new Vector3(p.x, p.y, L[3 * i + 2] * zScale);
            }

            // metric scale from bone lengths: world landmarks are metres, px are pixels at roughly the same depth
            float metric = 0, pixels = 0;
            for (int b = 0; b < ScaleBones.Length; b += 2)
            {
                int i = ScaleBones[b], j = ScaleBones[b + 1];
                var wi = new Vector3(Wl[3 * i], Wl[3 * i + 1], Wl[3 * i + 2]);
                var wj = new Vector3(Wl[3 * j], Wl[3 * j + 1], Wl[3 * j + 2]);
                metric += (wi - wj).magnitude;
                pixels += (px[i] - px[j]).magnitude;
            }
            float f = 0.5f * W / Mathf.Tan(0.5f * hfovDeg * Mathf.Deg2Rad);
            float mPerPx = metric / Mathf.Max(1f, pixels);      // metres per pixel at the hand
            float Z = f * mPerPx;                                 // distance of the wrist from the camera
            Vector2 c = new Vector2(0.5f * W, 0.5f * H);
            for (int i = 0; i < 21; i++)
            {
                float zi = Z + (px[i].z - px[0].z) * mPerPx;
                h.cam[i] = new Vector3((px[i].x - c.x) * zi / f, (px[i].y - c.y) * zi / f, zi);
            }

            // next crop from these landmarks (MediaPipe: rotation wrist->middle MCP, scale 2.0, shift 0.1 to the fingers)
            var w0 = new float2(h.img[0].x, h.img[0].y);
            var m9 = new float2(h.img[9].x, h.img[9].y);
            if (flipX) { w0.x = W - w0.x; m9.x = W - m9.x; }
            var du = m9 - w0;
            float rot = 0.5f * Mathf.PI + math.atan2(du.y, du.x);
            var up = du / math.max(1e-5f, math.length(du));
            var right = new float2(up.y, -up.x);
            float minU = 1e9f, maxU = -1e9f, minR = 1e9f, maxR = -1e9f;
            for (int i = 0; i < 21; i++)
            {
                var p = new float2(flipX ? W - h.img[i].x : h.img[i].x, h.img[i].y) - w0;
                float u = math.dot(p, up), r = math.dot(p, right);
                minU = Mathf.Min(minU, u); maxU = Mathf.Max(maxU, u); minR = Mathf.Min(minR, r); maxR = Mathf.Max(maxR, r);
            }
            float hgt = maxU - minU, wid = maxR - minR;
            var centre = w0 + up * (0.5f * (minU + maxU)) + right * (0.5f * (minR + maxR));
            float size = Mathf.Max(hgt, wid);
            centre += up * (0.1f * size);
            h.roiC = centre; h.roiS = size * 2.0f; h.roiR = rot;
            return true;
        }

        // ------------------------------------------------------------------ helpers
        static ComputeShader cs;
        static int kernel;

        static void SampleImage(Texture src, Tensor<float> dst, float2x3 M)
        {
            if (!cs) { cs = Resources.Load<ComputeShader>("Hands/HandImageTransform"); kernel = cs.FindKernel("ImageSample"); }
            var data = ComputeTensorData.Pin(dst, false);
            cs.SetTexture(kernel, "X_tex2D", src);
            cs.SetBuffer(kernel, "Optr", data.buffer);
            cs.SetInt("O_height", dst.shape[1]);
            cs.SetInt("O_width", dst.shape[2]);
            cs.SetInt("O_channels", dst.shape[3]);
            cs.SetInt("X_height", src.height);
            cs.SetInt("X_width", src.width);
            cs.SetMatrix("affineMatrix", new Matrix4x4(new Vector4(M[0][0], M[0][1]), new Vector4(M[1][0], M[1][1]), new Vector4(M[2][0], M[2][1]), Vector4.zero));
            cs.Dispatch(kernel, (dst.shape[1] + 7) / 8, (dst.shape[1] + 7) / 8, 1);
        }

        static float Sigmoid(float x) => 1f / (1f + Mathf.Exp(-x));

        static float IoU(float4 a, float4 b)
        {
            float ax0 = a.x - a.z / 2, ax1 = a.x + a.z / 2, ay0 = a.y - a.w / 2, ay1 = a.y + a.w / 2;
            float bx0 = b.x - b.z / 2, bx1 = b.x + b.z / 2, by0 = b.y - b.w / 2, by1 = b.y + b.w / 2;
            float iw = Mathf.Max(0, Mathf.Min(ax1, bx1) - Mathf.Max(ax0, bx0)), ih = Mathf.Max(0, Mathf.Min(ay1, by1) - Mathf.Max(ay0, by0));
            float i = iw * ih;
            return i / Mathf.Max(1e-6f, a.z * a.w + b.z * b.w - i);
        }

        static float[,] LoadAnchors(string csv)
        {
            var a = new float[NumAnchors, 4];
            var lines = csv.Split('\n');
            for (int i = 0; i < NumAnchors; i++)
            {
                var v = lines[i].Split(',');
                for (int j = 0; j < 4; j++) a[i, j] = float.Parse(v[j], CultureInfo.InvariantCulture);
            }
            return a;
        }
    }

    /// <summary>2x3 affine helpers from Unity's BlazeHand sample.</summary>
    public static class BlazeMath
    {
        public static float2x3 mul(float2x3 a, float2x3 b) => new float2x3(
            a[0][0] * b[0][0] + a[1][0] * b[0][1], a[0][0] * b[1][0] + a[1][0] * b[1][1], a[0][0] * b[2][0] + a[1][0] * b[2][1] + a[2][0],
            a[0][1] * b[0][0] + a[1][1] * b[0][1], a[0][1] * b[1][0] + a[1][1] * b[1][1], a[0][1] * b[2][0] + a[1][1] * b[2][1] + a[2][1]);
        public static float2 mul(float2x3 a, float2 b) => new float2(a[0][0] * b.x + a[1][0] * b.y + a[2][0], a[0][1] * b.x + a[1][1] * b.y + a[2][1]);
        public static float2x3 Rotation(float t) { float s = math.sin(t), c = math.cos(t); return new float2x3(c, -s, 0, s, c, 0); }
        public static float2x3 Translation(float2 d) => new float2x3(1, 0, d.x, 0, 1, d.y);
        public static float2x3 Scale(float2 s) => new float2x3(s.x, 0, 0, 0, s.y, 0);
    }
}
