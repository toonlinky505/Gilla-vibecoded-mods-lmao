// GillaSimple.cs - minimal HUD menu for Gilla (Quest standalone)
using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using UnityEngine.XR;

[assembly: MelonInfo(typeof(GillaSimple.SimpleMenu), "GillaSimple", "1.0.0", "Venice")]
[assembly: MelonGame(null, null)]

namespace GillaSimple
{
    public class SimpleMenu : MelonMod
    {
        const float W = 0.44f;
        const float H = 0.036f;
        const float GAP = 0.004f;

        static readonly Color BgColor = new Color(0.05f, 0.05f, 0.10f, 0.95f);
        static readonly Color SelColor = new Color(0.45f, 0.18f, 0.78f, 0.98f);
        static readonly Color OnColor = new Color(0.25f, 0.95f, 0.55f, 1f);
        static readonly Color TxtColor = new Color(0.94f, 0.94f, 0.94f, 1f);

        GameObject panel;
        TextMesh[] labels = new TextMesh[0];
        GameObject[] bars = new GameObject[0];
        string[] names = new string[0];

        int cursor;
        bool open;

        bool fly;
        bool noGravity;
        bool esp;
        bool tags;
        bool longArms;
        float flySpeed = 6f;

        Vector3 checkpoint;
        bool hasCheckpoint;

        Transform head;
        Transform rig;
        Transform leftHand;
        Transform rightHand;
        Transform armL;
        Transform armR;
        Vector3 baseL = Vector3.one;
        Vector3 baseR = Vector3.one;

        bool prevY;
        bool prevClick;
        float navLock;
        float cacheTimer;

        static Font font;

        readonly List<TextMesh> tagObjects = new List<TextMesh>();
        readonly List<GameObject> platforms = new List<GameObject>();
        readonly Dictionary<Renderer, Color[]> tinted = new Dictionary<Renderer, Color[]>();

        public override void OnInitializeMelon()
        {
            LoggerInstance.Msg("GillaSimple loaded. Press left Y.");
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            head = null;
            rig = null;
            leftHand = null;
            rightHand = null;
            armL = null;
            armR = null;
            open = false;

            if (panel != null) panel.SetActive(false);

            ClearTags();

            for (int i = 0; i < platforms.Count; i++)
            {
                if (platforms[i] != null) UnityEngine.Object.Destroy(platforms[i]);
            }
            platforms.Clear();
            tinted.Clear();
        }

        public override void OnUpdate()
        {
            try
            {
                cacheTimer = cacheTimer + Time.deltaTime;
                if (cacheTimer > 0.5f)
                {
                    cacheTimer = 0f;
                    CacheRefs();
                }

                ReadInput();

                if (open) Draw();

                Tick();
            }
            catch (Exception e)
            {
                LoggerInstance.Error(e.ToString());
            }
        }

        void CacheRefs()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            head = cam.transform;
            rig = cam.transform.root;

            if (rig == null) return;

            if (leftHand == null) leftHand = FindDeep(rig, "lefthand", "left_hand", "left hand");
            if (rightHand == null) rightHand = FindDeep(rig, "righthand", "right_hand", "right hand");

            if (armL == null)
            {
                armL = FindDeep(rig, "leftarm", "left_arm", "left arm");
                if (armL != null) baseL = armL.localScale;
            }

            if (armR == null)
            {
                armR = FindDeep(rig, "rightarm", "right_arm", "right arm");
                if (armR != null) baseR = armR.localScale;
            }
        }

        static Transform FindDeep(Transform root, string a, string b, string c)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < all.Length; i++)
            {
                string n = all[i].name.ToLower();
                if (n.Contains(a)) return all[i];
                if (n.Contains(b)) return all[i];
                if (n.Contains(c)) return all[i];
            }

            return null;
        }

        static bool Button(XRNode node, InputFeatureUsage<bool> usage)
        {
            bool v;

            try
            {
                InputDevice d = InputDevices.GetDeviceAtXRNode(node);
                if (d.TryGetFeatureValue(usage, out v)) return v;
            }
            catch { }

            return false;
        }

        static Vector2 Axis(XRNode node)
        {
            Vector2 v;

            try
            {
                InputDevice d = InputDevices.GetDeviceAtXRNode(node);
                if (d.TryGetFeatureValue(CommonUsages.primary2DAxis, out v)) return v;
            }
            catch { }

            return Vector2.zero;
        }

        void ReadInput()
        {
            bool y = Button(XRNode.LeftHand, CommonUsages.primaryButton);
            if (y && !prevY) Toggle();
            prevY = y;

            if (!open) return;

            bool click = Button(XRNode.LeftHand, CommonUsages.primary2DAxisClick);
            if (click && !prevClick) Fire(cursor);
            prevClick = click;

            if (Time.unscaledTime < navLock) return;

            Vector2 a = Axis(XRNode.LeftHand);

            if (a.y > 0.6f)
            {
                cursor = cursor - 1;
                if (cursor < 0) cursor = names.Length - 1;
                navLock = Time.unscaledTime + 0.18f;
            }
            else if (a.y < -0.6f)
            {
                cursor = cursor + 1;
                if (cursor >= names.Length) cursor = 0;
                navLock = Time.unscaledTime + 0.18f;
            }
        }

        void Toggle()
        {
            if (panel == null) Build();

            open = !open;
            panel.SetActive(open);
            cursor = 0;
        }

        void Build()
        {
            names = new string[]
            {
                "Fly",
                "Fly speed",
                "No gravity",
                "Long arms",
                "ESP",
                "Nametags",
                "Spawn platform",
                "Set checkpoint",
                "Teleport",
                "Close"
            };

            labels = new TextMesh[names.Length];
            bars = new GameObject[names.Length];

            panel = new GameObject("GillaSimplePanel");
            UnityEngine.Object.DontDestroyOnLoad(panel);

            float total = 0.05f + names.Length * (H + GAP) + 0.02f;

            MakeBox(panel.transform, new Vector3(W, total, 0.003f),
                    new Vector3(0f, -total * 0.5f + 0.025f, 0f), BgColor);

            TextMesh title = MakeText(panel.transform, "GILLA // SIMPLE", 0.034f,
                                      new Vector3(-W * 0.5f + 0.012f, 0.006f, -0.004f));
            title.color = OnColor;

            for (int i = 0; i < names.Length; i++)
            {
                float y = -(0.045f + i * (H + GAP));

                bars[i] = MakeBox(panel.transform, new Vector3(W - 0.02f, H, 0.002f),
                                  new Vector3(0f, y, 0f), BgColor);

                labels[i] = MakeText(panel.transform, names[i], 0.021f,
                                     new Vector3(-W * 0.5f + 0.012f, y, -0.004f));
            }

            panel.SetActive(false);
        }

        static Material MakeMat(Color c)
        {
            Shader sh = Shader.Find("Unlit/Color");
            if (sh == null) sh = Shader.Find("Sprites/Default");

            Material m = new Material(sh);
            m.color = c;
            return m;
        }

        static Font GetFont()
        {
            if (font != null) return font;

            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (font == null) { try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
            if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 48);

            return font;
        }

        GameObject MakeBox(Transform parent, Vector3 scale, Vector3 pos, Color c)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            go.transform.localPosition = pos;

            Collider col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.material = MakeMat(c);

            return go;
        }

        static TextMesh MakeText(Transform parent, string s, float size, Vector3 pos)
        {
            GameObject go = new GameObject("label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;

            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = s;
            tm.font = GetFont();
            tm.fontSize = 48;
            tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleLeft;
            tm.alignment = TextAlignment.Left;
            tm.color = TxtColor;

            return tm;
        }

        bool IsOn(int i)
        {
            if (i == 0) return fly;
            if (i == 2) return noGravity;
            if (i == 3) return longArms;
            if (i == 4) return esp;
            if (i == 5) return tags;
            return false;
        }

        string Status(int i)
        {
            if (i == 1) return "[" + flySpeed.ToString("0") + "]";
            if (i == 7) return hasCheckpoint ? "[set]" : "[none]";
            if (i == 6 || i == 8 || i == 9) return "";
            return IsOn(i) ? "[ON]" : "[off]";
        }

        void Draw()
        {
            if (head == null) return;

            panel.transform.position = head.position + head.forward * 0.5f - head.right * 0.15f - head.up * 0.10f;
            panel.transform.rotation = Quaternion.LookRotation(panel.transform.position - head.position, Vector3.up);

            for (int i = 0; i < names.Length; i++)
            {
                bool sel = i == cursor;

                MeshRenderer mr = bars[i].GetComponent<MeshRenderer>();
                if (mr != null) mr.material.color = sel ? SelColor : BgColor;

                labels[i].text = (sel ? "> " : "  ") + names[i] + "  " + Status(i);
                labels[i].color = sel ? Color.white : (IsOn(i) ? OnColor : TxtColor);
            }
        }

        void Fire(int i)
        {
            if (i == 0) fly = !fly;
            else if (i == 1)
            {
                flySpeed = flySpeed + 2f;
                if (flySpeed > 20f) flySpeed = 2f;
            }
            else if (i == 2)
            {
                noGravity = !noGravity;
                ApplyGravity();
            }
            else if (i == 3)
            {
                longArms = !longArms;
                ApplyArms();
            }
            else if (i == 4)
            {
                esp = !esp;
                if (!esp) Untint();
            }
            else if (i == 5)
            {
                tags = !tags;
                if (!tags) ClearTags();
            }
            else if (i == 6) SpawnPlatform();
            else if (i == 7)
            {
                if (rig != null)
                {
                    checkpoint = rig.position;
                    hasCheckpoint = true;
                }
            }
            else if (i == 8)
            {
                if (rig != null && hasCheckpoint) rig.position = checkpoint;
            }
            else if (i == 9) open = false;
        }

        void ApplyGravity()
        {
            if (noGravity) Physics.gravity = Vector3.zero;
            else Physics.gravity = new Vector3(0f, -9.81f, 0f);
        }

        void ApplyArms()
        {
            float s = longArms ? 3f : 1f;
            if (armL != null) armL.localScale = baseL * s;
            if (armR != null) armR.localScale = baseR * s;
        }

        void SpawnPlatform()
        {
            GameObject p = new GameObject("GillaSimplePlatform");
            p.transform.localScale = new Vector3(0.5f, 0.04f, 0.5f);

            if (rightHand != null) p.transform.position = rightHand.position + Vector3.down * 0.25f;
            else if (head != null) p.transform.position = head.position + head.forward * 0.8f;

            p.AddComponent<BoxCollider>();

            MeshRenderer mr = p.AddComponent<MeshRenderer>();
            if (mr != null) mr.material = MakeMat(SelColor);

            platforms.Add(p);
        }

        void Tick()
        {
            if (rig == null || head == null) return;

            if (fly && Button(XRNode.RightHand, CommonUsages.gripButton))
            {
                Vector2 rs = Axis(XRNode.RightHand);
                Vector2 ls = Axis(XRNode.LeftHand);

                Vector3 fwd = head.forward;
                fwd.y = 0f;
                fwd.Normalize();

                Vector3 right = head.right;
                right.y = 0f;
                right.Normalize();

                Vector3 move = fwd * rs.y + right * rs.x;
                move = move * flySpeed * Time.deltaTime;
                move.y = move.y + ls.y * flySpeed * 0.7f * Time.deltaTime;

                rig.position = rig.position + move;
            }

            if (esp && Time.frameCount % 15 == 0) Tint();
            if (tags && Time.frameCount % 10 == 0) UpdateTags();
        }

        void Tint()
        {
            try
            {
                GameObject[] players = GameObject.FindGameObjectsWithTag("Player");

                for (int i = 0; i < players.Length; i++)
                {
                    if (rig != null && players[i].transform.root == rig.root) continue;

                    Renderer[] rs = players[i].GetComponentsInChildren<Renderer>();

                    for (int j = 0; j < rs.Length; j++)
                    {
                        if (rs[j] == null || tinted.ContainsKey(rs[j])) continue;

                        Material[] mats = rs[j].materials;
                        Color[] saved = new Color[mats.Length];

                        for (int k = 0; k < mats.Length; k++)
                        {
                            if (mats[k] != null)
                            {
                                saved[k] = mats[k].color;
                                mats[k].color = Color.magenta;
                            }
                        }

                        tinted[rs[j]] = saved;
                    }
                }
            }
            catch { }
        }

        void Untint()
        {
            foreach (KeyValuePair<Renderer, Color[]> kv in tinted)
            {
                if (kv.Key == null) continue;

                Material[] mats = kv.Key.materials;

                for (int k = 0; k < mats.Length && k < kv.Value.Length; k++)
                {
                    if (mats[k] != null) mats[k].color = kv.Value[k];
                }
            }

            tinted.Clear();
        }

        void UpdateTags()
        {
            try
            {
                GameObject[] players = GameObject.FindGameObjectsWithTag("Player");

                while (tagObjects.Count < players.Length)
                {
                    tagObjects.Add(MakeText(null, "", 0.03f, Vector3.zero));
                }

                int used = 0;

                for (int i = 0; i < players.Length; i++)
                {
                    if (rig != null && players[i].transform.root == rig.root) continue;
                    if (used >= tagObjects.Count) break;

                    TextMesh tm = tagObjects[used];
                    used = used + 1;

                    tm.text = players[i].name;
                    tm.transform.position = players[i].transform.position + Vector3.up * 1.9f;
                    tm.transform.rotation = Quaternion.LookRotation(tm.transform.position - head.position);
                }
            }
            catch { }
        }

        void ClearTags()
        {
            for (int i = 0; i < tagObjects.Count; i++)
            {
                if (tagObjects[i] != null) UnityEngine.Object.Destroy(tagObjects[i].gameObject);
            }

            tagObjects.Clear();
        }
    }
}
