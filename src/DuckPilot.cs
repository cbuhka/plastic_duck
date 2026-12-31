// DuckPilot 0.8.1 для Placid Plastic Duck Simulator (Unity 2022.3 IL2CPP, BepInEx 6). Только одиночная игра.
using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

[BepInPlugin("duckpilot", "DuckPilot", "0.8.1")]
public class DuckPilotPlugin : BasePlugin
{
    internal static ManualLogSource L;
    internal static ConfigEntry<float> Speed, Turbo, Accel, Hop, Horde, Dive, Rise, WakeAmount, MaxDepth;
    internal static ConfigEntry<int> Nose;
    internal static ConfigFile Cfg;

    public override void Load()
    {
        L = Log; Cfg = Config;
        Speed = Config.Bind("Duck", "Speed", 3f, "Обычная скорость, м/с. В игре меняется клавишами + и -");
        Turbo = Config.Bind("Duck", "Turbo", 3f, "Во сколько раз быстрее с Shift");
        Accel = Config.Bind("Duck", "Accel", 6f, "Как резко утка набирает скорость");
        Hop = Config.Bind("Duck", "Hop", 4f, "Сила прыжка");
        Horde = Config.Bind("Duck", "Horde", 2f, "Скорость остальных уток в режиме холивара");
        Dive = Config.Bind("Duck", "DiveSpeed", 5f, "Скорость погружения, м/с");
        Rise = Config.Bind("Duck", "RiseSpeed", 6f, "Наибольшая скорость всплытия, м/с");
        WakeAmount = Config.Bind("Duck", "Wake", 1f, "Заметность следа на воде, 0 - выключить");
        MaxDepth = Config.Bind("Duck", "MaxDepth", 30f, "Глубже этого утка не идёт, м");
        Nose = Config.Bind("Duck", "Nose", 0, "Где у модели клюв: 0, 90, 180 или 270 градусов (F2 в игре)");
        AddComponent<DuckPilot>();
        L.LogInfo("DuckPilot 0.8.1 loaded. F1 = руль");
    }
}

public class DuckPilot : MonoBehaviour
{
    public DuckPilot(IntPtr p) : base(p) { }

    bool on, war, hop, guiDead;
    string msg = "";
    float nextLog, hideAt;
    bool air;              // утка в воздухе после прыжка
    float home, lastVy;    // уровень воды и вертикальная скорость на прошлом шаге
    IntPtr airDuck;
    bool under;            // утка под водой после нырка
    float water, deep;     // уровень воды и самая большая глубина за нырок
    bool ghost, through;   // столкновения выключены; утка прошла сквозь дно
    Vector3 entry;         // где нырнула: туда же и вынырнет
    float floor, prevY; int stuck;   // глубина дна на этой карте, найденная самой уткой
    string map = ""; float mapAt;
    bool boost, rocket;    // Space под водой; вылет из глубины ещё не кончился
    DuckManager dry;       // утка, у которой выключена плавучесть
    readonly System.Collections.Generic.List<Suimono.Core.fx_buoyancy> dryParts = new System.Collections.Generic.List<Suimono.Core.fx_buoyancy>();
    float dryDrag;
    float calmY;
    Vector3 firstSafe;   // бассейн, откуда утка начала
    Vector3 safe; bool hasSafe; float safeAt; string safeMap;   // последнее место, где утка спокойно плавала
    float calmAt = -1f;
    Rigidbody ghostBody;
    readonly Wake wake = new Wake();
    bool wakeDead;
    float top, airAt, bestUp, bestFar, bestTime, bestDeep; Vector3 airFrom;   // рекорды за сеанс
    float yaw, levelUntil; // куда смотрит клюв и до какого времени выравнивать утку после приводнения

    static GeneralManager GM() { var g = GeneralManager.I; return g != null ? g : null; }

    // Почему сейчас нельзя рулить; null, если можно.
    static string Block(GeneralManager g)
    {
        if (g == null) return "Сначала зайдите в бассейн.";
        var r = g.Runner;
        if (r == null || !r.IsRunning) return "Сначала зайдите в бассейн.";
        if (!r.IsSinglePlayer) return "Сетевая игра: руль отключён.";
        return null;
    }

    static Rigidbody Body(GameObject d)
    {
        if (d == null) return null;
        var m = d.GetComponent<DuckManager>();
        if (m == null) return null;
        var rb = m.rb;
        return rb != null ? rb : d.GetComponent<Rigidbody>();
    }

    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    void Fail(string where, Exception e)
    {
        msg = "Ошибка: " + where + ", см. LogOutput.log";
        if (Time.unscaledTime < nextLog) return;
        nextLog = Time.unscaledTime + 5f;
        DuckPilotPlugin.L.LogError(where + ": " + e);
    }

    void Update()
    {
        try
        {
            if (Input.GetKeyDown(KeyCode.F1))
            {
                var why = on ? null : Block(GM());
                on = !on && why == null;
                if (!on) war = false;
                msg = why ?? (on ? "Руль у вас." : "");
                hideAt = Time.unscaledTime + 5f;
                DuckPilotPlugin.L.LogInfo("pilot " + (on ? "ON" : "OFF") + (why != null ? " (" + why + ")" : ""));
                if (on) { Map(); Describe(); }
            }
            if (!on) return;
            var g = GM();
            var b = Block(g);
            if (b != null) { on = war = false; msg = b; hideAt = Time.unscaledTime + 5f; return; }
            if (g.isPaused) return;
            g.ResetSwitchCounter();                       // чтобы игра сама не перескочила на другую утку
            if (g.mouseLook != null) g.mouseLook.ResetLastInput();

            if (Input.GetKeyDown(KeyCode.F2))
            {
                DuckPilotPlugin.Nose.Value = (DuckPilotPlugin.Nose.Value + 90) % 360;
                msg = "Клюв: " + DuckPilotPlugin.Nose.Value + "°";
            }
            if (Input.GetKeyDown(KeyCode.KeypadPlus) || Input.GetKeyDown(KeyCode.Equals)) Step(1.25f);
            if (Input.GetKeyDown(KeyCode.KeypadMinus) || Input.GetKeyDown(KeyCode.Minus)) Step(0.8f);
            if (Input.GetKeyDown(KeyCode.Space)) hop = true;
            if (Input.GetKeyDown(KeyCode.Q))
            {
                var d = g.GetCurrentDuck();
                var m = d != null ? d.GetComponent<DuckManager>() : null;
                if (m != null) m.DuckQuack();
            }
            if (Input.GetKeyDown(KeyCode.R))
            {
                var d = g.GetCurrentDuck();
                var rb = Body(d);
                if (rb != null) { air = under = false; DropGhost(); ToWater(g, d, rb, "Утка возвращена в воду."); }
            }
            if (Input.GetKeyDown(KeyCode.H))
            {
                war = !war;
                msg = war ? "ХОЛИВАР! Все на вас." : "Перемирие.";
                DuckPilotPlugin.L.LogInfo("war " + war);
            }
        }
        catch (Exception e) { Fail("управление", e); }
    }

    static void Step(float k)
    {
        var s = DuckPilotPlugin.Speed;
        s.Value = Mathf.Clamp(s.Value * k, 0.2f, 60f);
    }

    void Describe()
    {
        var g = GM();
        var d = g.GetCurrentDuck();
        var rb = Body(d);
        DuckPilotPlugin.L.LogInfo("ducks " + g.Ducks.Count + ", current " + (d != null ? d.name : "none") + (rb == null ? ", no body" :
            ", mass " + rb.mass + ", drag " + rb.drag + ", kinematic " + rb.isKinematic + ", scale " + d.transform.lossyScale.x +
            ", gravity " + rb.useGravity + ", y " + rb.position.y + ", limit " + d.GetComponent<DuckManager>().squareDistanceToDespawn + ", pos " + rb.position.ToString() + ", spawn " + (g.SpawnPoint != null ? g.SpawnPoint.position.ToString() : "none") + ", fixedDt " + Time.fixedDeltaTime + ", v " + rb.velocity.magnitude));
    }

    static void Drive(Rigidbody rb, Vector3 dir, float speed, float dt)
    {
        var v = rb.velocity;
        var want = new Vector3(dir.x * speed, 0f, dir.z * speed);
        var flat = new Vector3(v.x, 0f, v.z);
        flat = Vector3.MoveTowards(flat, want, DuckPilotPlugin.Accel.Value * Mathf.Max(1f, speed / 3f) * dt);
        rb.velocity = new Vector3(flat.x, v.y, flat.z);   // вертикаль оставляем воде
    }

    void FixedUpdate()
    {
        if (!on && !air && !under) return;
        try
        {
            var g = GM();
            if (Block(g) != null) { air = under = false; DropGhost(); return; }
            if (g.isPaused) return;
            var duck = g.GetCurrentDuck();
            var rb = Body(duck);
            var cam = Camera.main;
            if (rb == null || cam == null) { hop = air = under = false; DropGhost(); return; }
            float dt = Time.fixedDeltaTime;
            if (on && Time.time > mapAt) { mapAt = Time.time + 2f; Map(); }
            if (!on) { hop = false; Fly(duck, rb, dt); Dry(duck, under || air && rocket); return; }

            float x = Axis(KeyCode.D, KeyCode.RightArrow) - Axis(KeyCode.A, KeyCode.LeftArrow);
            float y = Axis(KeyCode.W, KeyCode.UpArrow) - Axis(KeyCode.S, KeyCode.DownArrow);
            var f = cam.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) { f = cam.transform.up; f.y = 0f; }
            f.Normalize();
            var dir = f * y + new Vector3(f.z, 0f, -f.x) * x;
            if (dir.sqrMagnitude > 0.01f)
            {
                dir.Normalize();
                bool turbo = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                Drive(rb, dir, DuckPilotPlugin.Speed.Value * (turbo ? DuckPilotPlugin.Turbo.Value : 1f), dt);
                float want = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg - DuckPilotPlugin.Nose.Value;
                yaw = want + DuckPilotPlugin.Nose.Value;
                if (!air && !under && Time.time > levelUntil)
                {
                float err = Mathf.DeltaAngle(rb.rotation.eulerAngles.y, want) * Mathf.Deg2Rad;
                var w = rb.angularVelocity;
                rb.angularVelocity = new Vector3(w.x, Mathf.Clamp(err * 6f, -6f, 6f), w.z);
                }
            }
            Watch(g, duck, rb);
            Fly(duck, rb, dt);
            Dry(duck, under || air && rocket);
            if (war)
            {
                var ducks = g.Ducks;
                var me = rb.position;
                for (int i = 0; i < ducks.Count; i++)
                {
                    var o = Body(ducks[i]);
                    if (o == null || o.isKinematic || o.Pointer == rb.Pointer) continue;
                    var to = me - o.position; to.y = 0f;
                    if (to.sqrMagnitude > 0.01f) Drive(o, to.normalized, DuckPilotPlugin.Horde.Value, dt);
                }
            }
        }
        catch (Exception e) { Fail("физика", e); }
    }

    void LateUpdate()
    {
        if (wakeDead) return;
        try
        {
            var g = on ? GM() : null;
            GameObject d = null; Rigidbody rb = null;
            if (g != null && !g.isPaused) { d = g.GetCurrentDuck(); rb = Body(d); }
            wake.Tick(rb, air || under);
        }
        catch (Exception e) { wakeDead = true; DuckPilotPlugin.L.LogError("след отключён: " + e); }
    }

    // Клюв туда же, куда движется утка: вниз при нырке, вверх при всплытии и взлёте.
    static void Orient(Rigidbody rb, float yaw, float pitch)
    {
        var goal = Quaternion.Euler(pitch, yaw, 0f) * Quaternion.Euler(0f, -DuckPilotPlugin.Nose.Value, 0f);
        var q = goal * Quaternion.Inverse(rb.rotation);
        if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
        var axis = new Vector3(q.x, q.y, q.z);
        float half = axis.magnitude;
        if (half < 0.0005f) { rb.angularVelocity = Vector3.zero; return; }
        float ang = 2f * Mathf.Atan2(half, q.w);
        rb.angularVelocity = axis / half * Mathf.Min(ang * 9f, 7f);
    }

    static float Pitch(Vector3 v)
    {
        float flat = Mathf.Sqrt(v.x * v.x + v.z * v.z);
        if (flat + Mathf.Abs(v.y) < 0.4f) return 0f;
        return Mathf.Clamp(-Mathf.Atan2(v.y, flat + 0.6f) * Mathf.Rad2Deg, -75f, 75f);
    }

    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    void Splash(GameObject duck)
    {
        var m = duck.GetComponent<DuckManager>();
        if (m != null) m.PlayBigSplash();
    }

    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    void Ghost(Rigidbody rb, bool v)
    {
        if (ghost == v) return;
        ghost = v;
        if (rb != null) rb.detectCollisions = !v;
        ghostBody = v ? rb : null;
    }

    // Нырок оборвался не всплытием: возвращаем утке столкновения в любом случае.
    void DropGhost() { if (!air && !under) Dry(null, false); if (ghost) { Ghost(ghostBody, false); } ghost = through = false; }

    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    void ToWater(GeneralManager g, GameObject d, Rigidbody rb, string why)
    {
        DuckPilotPlugin.L.LogInfo("back to water from " + rb.position.ToString() + " to " + (hasSafe && safeMap == map ? safe.ToString() : "spawn point"));
        rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
        if (!(hasSafe && safeMap == map))                  // эта утка на карте ещё не плавала: ищем воду под другими
        {
            var ducks = g.Ducks;
            for (int i = 0; i < ducks.Count; i++)
                if (ducks[i] != null && ducks[i].Pointer != d.Pointer && Wet(ducks[i])) { safe = firstSafe = ducks[i].transform.position; safeMap = map; hasSafe = true; break; }
        }
        if (hasSafe && safeMap == map)
        {
            var to = safe + new Vector3(0f, 0.4f, 0f);
            d.transform.position = to; rb.position = to;
            d.transform.rotation = rb.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
        else g.MoveDuckToSpawnPoint(d);
        msg = why;
        try { g.ChangeDuck(d); }                           // заново навести камеру
        catch (Exception e) { DuckPilotPlugin.L.LogWarning("camera: " + e.Message); }
    }

    static bool Wet(GameObject d)
    {
        var all = d.GetComponentsInChildren<Suimono.Core.fx_buoyancy>();
        for (int i = 0; i < all.Length; i++) if (all[i].isUnderwater) return true;
        return false;
    }

    // Запоминаем воду под уткой, а если она свалилась далеко вниз, возвращаем сами.
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    void Watch(GeneralManager g, GameObject d, Rigidbody rb)
    {
        var pos = rb.position;
        // Игра забирает утку дальше предела от нулевой точки карты. Чуть раньше просто возвращаем её в бассейн.
        if (pos.sqrMagnitude > d.GetComponent<DuckManager>().squareDistanceToDespawn * 0.94f)
        {
            air = under = false; DropGhost();
            if (hasSafe && safeMap == map) safe = firstSafe;
            ToWater(g, d, rb, "");
            return;
        }
        if (under) return;
        if (hasSafe && safeMap == map && pos.y < safe.y - 25f)
        {
            air = false; DropGhost();
            ToWater(g, d, rb, "Утка упала с высоты, вернул в воду.");
            return;
        }
        if (air || Time.time < safeAt || Mathf.Abs(rb.velocity.y) > 1f) return;
        safeAt = Time.time + 0.5f;
        float drift = Mathf.Abs(pos.y - calmY); calmY = pos.y;
        if (drift > 0.25f || Mathf.Abs(rb.velocity.y) > 0.4f) return;   // ещё погружается или всплывает
        if (Wet(d)) { if (!hasSafe || safeMap != map) firstSafe = pos; safe = pos; safeMap = map; hasSafe = true; }
    }

    static ConfigEntry<float> Rec(string map, string what) { return DuckPilotPlugin.Cfg.Bind("Records." + map, what, 0f, ""); }

    void Map()
    {
        var n = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? "";
        var c = n.ToCharArray();                           // имя карты идёт в файл настроек, лишние знаки убираем
        for (int i = 0; i < c.Length; i++)
            if (!(c[i] >= 'a' && c[i] <= 'z' || c[i] >= 'A' && c[i] <= 'Z' || c[i] >= '0' && c[i] <= '9')) c[i] = '_';
        n = new string(c);
        if (n == "") n = "map";
        if (n == map) return;
        map = n;
        bestUp = Rec(n, "Up").Value; bestFar = Rec(n, "Far").Value; bestTime = Rec(n, "Time").Value; bestDeep = Rec(n, "Deep").Value;
        DuckPilotPlugin.L.LogInfo("map " + n);
    }

    void SaveRec()
    {
        Rec(map, "Up").Value = bestUp; Rec(map, "Far").Value = bestFar; Rec(map, "Time").Value = bestTime; Rec(map, "Deep").Value = bestDeep;
    }

    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    void TakeOff(Vector3 from) { airFrom = from; top = 0f; airAt = Time.time; }

    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    void Landed(Vector3 to)
    {
        float far = Mathf.Sqrt((to.x - airFrom.x) * (to.x - airFrom.x) + (to.z - airFrom.z) * (to.z - airFrom.z)), t = Time.time - airAt;
        DuckPilotPlugin.L.LogInfo(map + ": flight up " + top.ToString("0.00") + " m, far " + far.ToString("0.00") + " m, time " + t.ToString("0.0") + " s");
        bool rec = top > bestUp || far > bestFar || t > bestTime;
        bestUp = Mathf.Max(bestUp, top); bestFar = Mathf.Max(bestFar, far); bestTime = Mathf.Max(bestTime, t);
        if (rec) SaveRec();
        msg = (rec ? "РЕКОРД! " : "Полёт: ") + top.ToString("0.0") + " м вверх, " + far.ToString("0.0") + " м вдаль, " + t.ToString("0.0") + " с";
    }

    // Скрипт плавучести игры гасит вертикальную скорость и не пускает вглубь. На нырок и вылет он выключается.
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    void Dry(GameObject duck, bool want)
    {
        if (!ReferenceEquals(dry, null) && (!want || dry == null || duck == null || dry.gameObject.Pointer != duck.Pointer))
        {
            foreach (var b in dryParts) if (b != null) b.enabled = true;
            if (dry != null && dry.rb != null) dry.rb.drag = dryDrag;
            dryParts.Clear(); dry = null;
        }
        if (!want || !ReferenceEquals(dry, null) || duck == null) return;
        var m = duck.GetComponent<DuckManager>();
        if (m == null || m.rb == null) return;
        dry = m; dryDrag = m.rb.drag;
        var all = duck.GetComponentsInChildren<Suimono.Core.fx_buoyancy>();
        for (int i = 0; i < all.Length; i++) if (all[i].enabled) { all[i].enabled = false; dryParts.Add(all[i]); }
        m.rb.drag = 0f;
    }

    static bool OpenAbove(Vector3 p, float water)
    {
        RaycastHit hit;
        if (!Physics.Raycast(new Vector3(p.x, water + 3f, p.z), Vector3.down, out hit, 40f, -5, QueryTriggerInteraction.Ignore)) return true;
        return hit.rigidbody != null || hit.point.y < water - 0.3f;
    }

    // Прыжок, приводнение, нырок и всплытие.
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    void Fly(GameObject duck, Rigidbody rb, float dt)
    {
        if ((air || under) && airDuck != rb.Pointer) { air = under = false; DropGhost(); }   // камера ушла на другую утку
        var v = rb.velocity;
        float y = rb.position.y;
        bool down = on && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C));

        if (hop)
        {
            hop = false;
            if (under) boost = true;
            else
            {
                if (!air) { TakeOff(rb.position); air = true; rocket = false; airDuck = rb.Pointer; home = y; yaw = rb.rotation.eulerAngles.y + DuckPilotPlugin.Nose.Value; }
                if (y < home + 12f)                        // выше не пускаем, иначе улетит совсем
                {
                    v.y = Mathf.Max(v.y, 0f) + DuckPilotPlugin.Hop.Value;
                    rb.velocity = v; lastVy = v.y;
                    return;
                }
            }
        }

        if (under && boost) down = false;
        if (under)
        {
            float depth = water - y;
            deep = Mathf.Max(deep, depth);
            // Дно ищем на ощупь: тянем вниз, а утка не опускается. Тогда столкновения выключаются, и она проходит насквозь.
            if (down && !through && depth > 0.4f && depth < DuckPilotPlugin.MaxDepth.Value - 1f)
            {
                stuck = prevY - y < 0.01f ? stuck + 1 : 0;
                if (stuck >= 8)
                {
                    through = true; floor = depth;
                    DuckPilotPlugin.L.LogInfo("floor at " + depth.ToString("0.00") + " m, map " + map);
                }
            }
            prevY = y;
            bool open = OpenAbove(rb.position, water);     // над уткой вода, а не бортик
            if (open) entry = rb.position;                 // последнее место, где можно всплыть
            Ghost(rb, through && depth > floor - 0.4f);    // выше дна стенки снова стенки
            float rise = Mathf.Min(DuckPilotPlugin.Rise.Value + deep * 0.45f, 15f) * (boost ? 1.35f : 1f);   // чем глубже, тем выше вылет
            if (down)
            {
                float dive = DuckPilotPlugin.Dive.Value + Mathf.Max(0f, depth - 2f) * 0.4f;
                v.y = Mathf.Lerp(v.y, depth < DuckPilotPlugin.MaxDepth.Value ? -Mathf.Min(dive, 12f) : 0f, 0.25f);
                msg = "Глубина " + Mathf.Max(0f, depth).ToString("0.0") + " м";
            }
            else
            {
                if (y >= water - 0.05f)                    // вынырнула
                {
                    under = boost = false; DropGhost();
                    if (deep > bestDeep) { bestDeep = deep; SaveRec(); msg = "РЕКОРД! Глубина " + deep.ToString("0.0") + " м"; }
                    DuckPilotPlugin.L.LogInfo(map + ": dive " + deep.ToString("0.00") + " m, out at " + v.y.ToString("0.0") + " m/s");
                    if (v.y > 1.5f)                        // разогналась - вылетает из воды
                    {
                        TakeOff(rb.position); air = rocket = true; home = water;
                        v.y = Mathf.Min(v.y, rise);
                        rb.velocity = v; lastVy = v.y;
                        Splash(duck);
                    }
                    else levelUntil = Time.time + 0.8f;
                    return;
                }
                v.y = Mathf.MoveTowards(v.y, rise, (boost ? 2f : 1f) * (14f + deep * 0.6f) * dt);   // чем глубже, тем сильнее разгон
                v.y = Mathf.Min(v.y, rise);
                if (through && !open && depth > floor - 0.4f)   // уплыла под бортик: ведём к ближайшей воде на её пути
                {
                    float left = Mathf.Max(0.15f, (depth - floor - 0.3f) / Mathf.Max(v.y, 2f));
                    var back = new Vector3(entry.x - rb.position.x, 0f, entry.z - rb.position.z) / left;
                    if (v.y > 0f) { back = Vector3.ClampMagnitude(back, 25f); v.x = back.x; v.z = back.z; }
                }
            }
            rb.velocity = v;
            Orient(rb, yaw, Pitch(v));
            return;
        }

        if (!air)
        {
            if (down)
            {
                under = true; airDuck = rb.Pointer; water = y; deep = 0f; through = boost = false; stuck = 0; prevY = 1e9f; entry = rb.position;
                yaw = rb.rotation.eulerAngles.y + DuckPilotPlugin.Nose.Value;
            }
            else if (Time.time < levelUntil) Orient(rb, yaw, 0f);
            return;
        }

        if (y <= home + 0.05f && v.y <= 0f)
        {
            air = false;
            Landed(rb.position);
            Splash(duck);
            if (down) { under = true; water = home; deep = 0f; through = boost = false; stuck = 0; prevY = 1e9f; entry = rb.position; return; }     // с прыжка сразу в нырок
            if (v.y < -3f) v.y = -3f;                      // чтобы не нырнула до дна
            rb.velocity = v;
            levelUntil = Time.time + 0.8f;
            return;
        }
        top = Mathf.Max(top, y - home);
        if (Mathf.Abs(v.y) > 0.4f) calmAt = -1f;
        else if (calmAt < 0f) calmAt = Time.time;
        else if (Time.time - calmAt > 0.5f) { calmAt = -1f; air = false; Landed(rb.position); return; }   // села на что-то твёрдое
        float fell = lastVy - v.y;                         // сколько уже сняла сама игра
        v.y -= Mathf.Max(0f, 9.81f * dt - Mathf.Max(0f, fell)) + (down ? 25f * dt : 0f);
        v.y = Mathf.Max(v.y, down ? -20f : -12f);
        rb.velocity = v; lastVy = v.y;
        Orient(rb, yaw, Pitch(v));
    }

    static float Axis(KeyCode a, KeyCode b) { return Input.GetKey(a) || Input.GetKey(b) ? 1f : 0f; }

    void OnGUI()
    {
        if (guiDead || (!on && (msg == "" || Time.unscaledTime > hideAt))) return;
        try
        {
            string s = on
                ? "DuckPilot 0.8.1   F1 - отпустить руль\nWASD/стрелки - плыть   Shift - турбо   Space - прыжок   Ctrl - нырнуть   Q - кря\nR - вернуть в воду   H - холивар " + (war ? "[ВКЛ]" : "[ВЫКЛ]") +
                  "   +/- скорость " + DuckPilotPlugin.Speed.Value.ToString("0.0") + "   F2 - клюв\n" + msg + (bestUp + bestDeep > 0f ? "\nРекорды карты: вверх " + bestUp.ToString("0.0") + " м, вдаль " + bestFar.ToString("0.0") + " м, " + bestTime.ToString("0.0") + " с, глубина " + bestDeep.ToString("0.0") + " м" : "")
                : "DuckPilot 0.8.1   F1 - взять руль\n" + msg;
            GUI.Box(new Rect(12f, 12f, 520f, on ? 98f : 48f), s);
        }
        catch (Exception e) { guiDead = true; DuckPilotPlugin.L.LogError("панель отключена: " + e); }
    }
}

// След на воде: одна лента с нарисованной в коде текстурой (усы, поперечная рябь, пена), расширяется и тает.
public class Wake
{
    const int N = 80, Across = 5, TW = 64, TH = 256;
    const float Life = 3f, StepTime = 0.05f, TexLen = 2.4f;
    struct P { public Vector3 pos; public float born, power, dist; public int seg; }
    readonly P[] pts = new P[N];
    int count, head, seg;          // head - куда писать следующую точку
    float nextPoint, findAt;
    IntPtr last; Vector3 lastPos;
    GameObject go; Mesh mesh;
    Il2CppStructArray<Vector3> verts; Il2CppStructArray<Color> cols; Il2CppStructArray<Vector2> uvs;
    Suimono.Core.SuimonoModule water; bool logged;

    int At(int i) { return (head - count + i + 2 * N) % N; }

    public void Tick(Rigidbody rb, bool offWater)
    {
        float now = Time.time, amount = DuckPilotPlugin.WakeAmount.Value;
        if (rb != null && amount > 0f)
        {
            if (water == null && now >= findAt)
            {
                findAt = now + 5f;
                water = UnityEngine.Object.FindObjectOfType<Suimono.Core.SuimonoModule>();
            }
            Add(rb, offWater, now);
        }
        while (count > 0 && now - pts[At(0)].born > Life) count--;
        if (count < 2) { if (go != null && go.activeSelf) go.SetActive(false); return; }
        if (go == null) Build();
        if (!go.activeSelf) go.SetActive(true);
        Draw(now, amount);
    }

    void Add(Rigidbody rb, bool offWater, float now)
    {
        var pos = rb.position; var v = rb.velocity;
        float speed = Mathf.Sqrt(v.x * v.x + v.z * v.z);
        bool jumped = last != rb.Pointer || (pos - lastPos).sqrMagnitude > 9f;
        last = rb.Pointer; lastPos = pos;
        if (offWater || speed < 1.2f || jumped) { seg++; nextPoint = 0f; return; }   // след обрывается
        float y = pos.y, power = Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(1.2f, 7f, speed));
        if (water != null)
        {
            float h = water.SuimonoGetHeight(pos, "surfaceLevel");
            if (!logged) { logged = true; DuckPilotPlugin.L.LogInfo("surface " + h + ", duck y " + pos.y); }
            if (h != 0f && Mathf.Abs(h - pos.y) < 0.8f) y = h;
        }
        bool same = count > 0 && pts[At(count - 1)].seg == seg;
        // последняя точка едет вместе с уткой, пока не пора ставить новую
        bool fresh = !same || now >= nextPoint;
        if (fresh)
        {
            nextPoint = now + StepTime;
            head = (head + 1) % N; if (count < N) count++;
        }
        int me = At(count - 1);
        float dist = 0f;
        if (count > 1 && pts[At(count - 2)].seg == seg)
        {
            var q = pts[At(count - 2)];
            dist = q.dist + Mathf.Sqrt((pos.x - q.pos.x) * (pos.x - q.pos.x) + (pos.z - q.pos.z) * (pos.z - q.pos.z));
        }
        pts[me] = new P { pos = new Vector3(pos.x, y + 0.03f, pos.z), born = now, power = power, dist = dist, seg = seg };
    }

    static float Hash(int x, int y, int s)
    {
        unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 974634777); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xffff) / 65535f; }
    }
    static float Noise(float x, float y, int py, int s)    // по длине повторяется без шва
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        float fx = x - xi, fy = y - yi; fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        float a = Hash(xi, yi % py, s), b = Hash(xi + 1, yi % py, s), c = Hash(xi, (yi + 1) % py, s), d = Hash(xi + 1, (yi + 1) % py, s);
        return (a + (b - a) * fx) * (1f - fy) + (c + (d - c) * fx) * fy;
    }
    static float Bump(float x, float c, float w) { float t = (x - c) / w; return (float)Math.Exp(-t * t); }

    static Texture2D Paint()
    {
        var px = new Il2CppStructArray<Color>(TW * TH);
        for (int j = 0; j < TH; j++)
            for (int i = 0; i < TW; i++)
            {
                float u = (i + 0.5f) / TW, v = (j + 0.5f) / TH, x = u * 2f - 1f, ax = Math.Abs(x), k = 1f - x * x;
                float n = 0.6f * Noise(u * 6f, v * 24f, 24, 1) + 0.4f * Noise(u * 13f, v * 52f, 52, 2);
                float crest = (float)Math.Sin(2.0 * Math.PI * (v * 5f - x * x * 0.9f));
                float up = Math.Max(crest, 0f), dn = Math.Max(-crest, 0f);
                float light = Bump(ax, 0.80f, 0.10f) * (0.45f + 0.75f * n) * 0.75f + Bump(ax, 0.52f, 0.08f) * 0.22f * (0.5f + n)
                    + up * up * k * 0.20f + Bump(x, 0f, 0.20f) * Mathf.Clamp01((n - 0.38f) * 3f) * 0.60f;
                float dark = Bump(ax, 0.66f, 0.06f) * 0.28f + dn * dn * k * 0.14f;
                float a = Mathf.Clamp01(light + dark) * Mathf.Clamp01((1f - ax) / 0.08f);
                float c = Mathf.Clamp(light / Math.Max(light + dark, 0.0001f), 0.05f, 1f);
                px[j * TW + i] = new Color(c * 0.92f, c, c, a);
            }
        var t = new Texture2D(TW, TH, TextureFormat.RGBA32, true);
        t.SetPixels(px);
        t.wrapMode = TextureWrapMode.Repeat;
        t.filterMode = FilterMode.Trilinear;
        t.anisoLevel = 8;
        t.Apply(true);
        t.hideFlags = HideFlags.HideAndDontSave;
        return t;
    }

    void Build()
    {
        var sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("UI/Default");
        if (sh == null) throw new Exception("нет подходящего шейдера");
        go = new GameObject("DuckPilotWake");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        mesh = new Mesh(); mesh.MarkDynamic();
        verts = new Il2CppStructArray<Vector3>(N * Across);
        cols = new Il2CppStructArray<Color>(N * Across);
        uvs = new Il2CppStructArray<Vector2>(N * Across);
        var tri = new Il2CppStructArray<int>((N - 1) * (Across - 1) * 6);   // Sprites/Default рисует обе стороны
        int t = 0;
        for (int i = 0; i < N - 1; i++)
            for (int k = 0; k < Across - 1; k++)
            {
                int a = i * Across + k, c = a + Across;
                tri[t++] = a; tri[t++] = c; tri[t++] = a + 1; tri[t++] = a + 1; tri[t++] = c; tri[t++] = c + 1;
            }
        mesh.vertices = verts; mesh.colors = cols; mesh.uv = uvs; mesh.triangles = tri;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        var m = new Material(sh); m.renderQueue = 3900;    // поверх воды
        m.mainTexture = Paint();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        DuckPilotPlugin.L.LogInfo("wake ready");
    }

    // Средняя точка по соседям того же куска следа: повороты выходят плавными.
    Vector3 Smooth(int i, int w)
    {
        int s = pts[At(i)].seg;
        for (int k = 1; k <= w; k++)
            if (i - k < 0 || i + k >= count || pts[At(i - k)].seg != s || pts[At(i + k)].seg != s) { w = k - 1; break; }
        var sum = Vector3.zero;
        for (int k = -w; k <= w; k++) sum += pts[At(i + k)].pos;
        return sum / (2 * w + 1);
    }

    void Draw(float now, float amount)
    {
        float light = Mathf.Clamp(RenderSettings.ambientLight.grayscale * 1.6f, 0.4f, 1f);   // ночью не светится
        var side = Vector3.right;
        for (int i = 0; i < N; i++)
        {
            int j = Mathf.Min(i, count - 1);               // лишние вершины собраны в последней точке
            var p = pts[At(j)];
            var c = Smooth(j, 3);
            int a = j > 0 && pts[At(j - 1)].seg == p.seg ? j - 1 : j, b = j < count - 1 && pts[At(j + 1)].seg == p.seg ? j + 1 : j;
            if (a != b)
            {
                var f = Smooth(b, 3) - Smooth(a, 3); f.y = 0f;
                if (f.sqrMagnitude > 0.00001f) { f.Normalize(); side = new Vector3(f.z, 0f, -f.x); }
            }
            bool edge = a == j && j < count - 1 || i >= count;   // начало куска гасим, чтобы куски не склеивались
            bool tail = b == j && j < count - 1;
            float age = Mathf.Clamp(now - p.born, 0f, Life), k = 1f - age / Life;
            float alpha = edge || tail ? 0f : Mathf.Clamp01(p.power * Mathf.Pow(k, 1.3f) * amount);
            float half = 0.20f + (0.25f + 0.30f * p.power) * age;
            for (int q = 0; q < Across; q++)
            {
                float u = q / (Across - 1f);
                int o = i * Across + q;
                verts[o] = c + side * ((u * 2f - 1f) * half);
                uvs[o] = new Vector2(u, p.dist / TexLen);
                cols[o] = new Color(light, light, light, alpha);
            }
        }
        mesh.vertices = verts; mesh.colors = cols; mesh.uv = uvs;
        mesh.bounds = new Bounds(pts[At(count - 1)].pos, new Vector3(200f, 50f, 200f));
    }
}
