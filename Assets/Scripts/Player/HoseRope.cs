using UnityEngine;

/// Рукав шланга від гідранта до пожежника. Verlet-мотузка: провисає, лягає на підлогу,
/// огинає двері й меблі. Довжина обмежена — коли шланг натягнутий, він тягне гравця назад.
/// Тобто куди дотягнеться вода — теж частина рішення гравця.
[DefaultExecutionOrder(50)]
[RequireComponent(typeof(LineRenderer))]
public class HoseRope : MonoBehaviour
{
    public Transform anchor;
    public Transform follow;
    public Vector3 endLocal = new Vector3(0.2f, -0.6f, 0.1f);
    public float maxLength = 22f;
    [SerializeField] int points = 48;
    [SerializeField] float radius = 0.035f;
    [SerializeField] int iterations = 10;
    public LayerMask collisionMask = ~0;

    LineRenderer lr;
    Vector3[] pos, prev, start, iterStart;
    bool toBody;

    // Двері кухні: коли гравець усередині, шланг проходить через дверний проріз
    bool hasRoom;
    Bounds room;
    Vector3 doorPoint;
    float segLen;
    CharacterController player;
    float tautUntil;

    public bool IsTaut => Time.time < tautUntil;
    Hydrant hydrant;

    void Start()
    {
        lr = GetComponent<LineRenderer>();
        if (!follow && Camera.main) follow = Camera.main.transform;
        if (!anchor || !follow) { enabled = false; return; }
        // Гідрант: поки шланг не під'єднано, рукав починається з муфти, що лежить на тротуарі
        hydrant = Hydrant.Ensure(anchor);
        anchor = hydrant.CurrentAnchor;
        player = follow.GetComponentInParent<CharacterController>();

        // Якщо в гравця є тіло з брандспойтом — рукав кріпиться до хвоста брандспойта в руці
        var body = FindAnyObjectByType<PlayerBody>();
        if (body && body.HoseTail) { follow = body.HoseTail; toBody = true; }

        pos = new Vector3[points];
        prev = new Vector3[points];
        start = new Vector3[points];
        iterStart = new Vector3[points];

        var doorstep = GameObject.Find("Street/Doorstep");
        var floor = GameObject.Find("Kitchen/Room/Floor");
        if (doorstep && floor && floor.TryGetComponent(out Renderer fr))
        {
            room = fr.bounds;
            room.Expand(new Vector3(0f, 6f, 0f));
            var d = doorstep.transform.position;
            doorPoint = new Vector3(d.x, fr.bounds.max.y + radius + 0.02f, fr.bounds.min.z); // поріг, по центру прорізу
            hasRoom = true;
        }
        segLen = maxLength / (points - 1);
        Vector3 a = anchor.position, b = EndPoint();
        for (int i = 0; i < points; i++) pos[i] = prev[i] = Vector3.Lerp(a, b, i / (float)(points - 1));
        lr.positionCount = points;
        for (int k = 0; k < 120; k++) Step(1f / 60f); // одразу лежить, а не падає на старті
    }

    Vector3 EndPoint()
    {
        if (toBody) return follow.position;
        Vector3 p = follow.TransformPoint(endLocal);
        if (player) p.y = Mathf.Max(p.y, player.transform.position.y - 0.85f);
        return p;
    }

    void LateUpdate()
    {
        if (hydrant) anchor = hydrant.CurrentAnchor;
        Step(Mathf.Min(Time.deltaTime, 1f / 30f));
        lr.SetPositions(pos);

        float len = 0f;
        for (int i = 1; i < points; i++) len += Vector3.Distance(pos[i - 1], pos[i]);
        float limit = maxLength * 1.03f;
        if (len > limit && player)
        {
            Vector3 dir = pos[points - 2] - pos[points - 1];
            dir.y = 0f;
            if (dir.sqrMagnitude > 1e-4f)
            {
                player.Move(dir.normalized * Mathf.Min(len - limit, 0.5f) * 0.5f);
                tautUntil = Time.time + 0.6f;
            }
        }
    }

    void Step(float dt)
    {
        System.Array.Copy(pos, start, points);
        Vector3 g = Physics.gravity * dt * dt;
        for (int i = 1; i < points - 1; i++)
        {
            Vector3 v = (pos[i] - prev[i]) * 0.97f;
            prev[i] = pos[i];
            pos[i] += v + g;
        }
        pos[0] = prev[0] = anchor.position;
        pos[points - 1] = prev[points - 1] = EndPoint();

        // Гравець на кухні — вузол, найближчий до дверей, тримаємо в прорізі
        int doorNode = -1;
        if (hasRoom && room.Contains(follow.position))
        {
            float best = float.MaxValue;
            for (int i = 1; i < points - 1; i++)
            {
                float dd = (pos[i] - doorPoint).sqrMagnitude;
                if (dd < best) { best = dd; doorNode = i; }
            }
        }

        for (int it = 0; it < iterations; it++)
        {
            System.Array.Copy(pos, iterStart, points);
            if (doorNode > 0) pos[doorNode] = doorPoint;
            for (int i = 0; i < points - 1; i++)
            {
                Vector3 d = pos[i + 1] - pos[i];
                float l = d.magnitude;
                if (l <= segLen || l < 1e-6f) continue; // лише проти розтягу — шланг вільно провисає
                Vector3 corr = d * ((l - segLen) / l);
                bool pa = i == 0, pb = i + 1 == points - 1;
                if (pa && !pb) pos[i + 1] -= corr;
                else if (!pa && pb) pos[i] += corr;
                else if (!pa && !pb) { pos[i] += corr * 0.5f; pos[i + 1] -= corr * 0.5f; }
            }
            if (doorNode > 0) pos[doorNode] = doorPoint;
            // Безперервна перевірка: жоден вузол не проходить крізь стіну навіть за одну ітерацію
            for (int i = 1; i < points - 1; i++)
            {
                if (i == doorNode || (pos[i] - iterStart[i]).sqrMagnitude < 1e-6f) continue;
                if (Physics.Linecast(iterStart[i], pos[i], out var hit, collisionMask, QueryTriggerInteraction.Ignore))
                    pos[i] = hit.point + hit.normal * radius;
            }
        }
        Collide();
        SegmentCheck();
    }

    /// Вузли можуть лежати по різні боки стіни, а відрізок між ними — проходити крізь неї.
    /// Якщо відрізок на початку кадру був вільний, а тепер перетинає перешкоду —
    /// ставимо вузол, що зрушив найбільше, до стіни. Шланг огинає кути замість протікати крізь стіну.
    void SegmentCheck()
    {
        for (int i = 0; i < points - 1; i++)
        {
            if (!Physics.Linecast(pos[i], pos[i + 1], collisionMask, QueryTriggerInteraction.Ignore)) continue;
            if (Physics.Linecast(start[i], start[i + 1], collisionMask, QueryTriggerInteraction.Ignore)) continue;
            bool pa = i == 0, pb = i + 1 == points - 1;
            float da = pa ? -1f : (pos[i] - start[i]).sqrMagnitude;
            float db = pb ? -1f : (pos[i + 1] - start[i + 1]).sqrMagnitude;
            int k = da >= db ? i : i + 1;
            if (k == 0 || k == points - 1) continue;
            int o = k == i ? i + 1 : i;
            // Ставимо вузол до стіни з боку сусіда — далі гравітація стягне його вниз уздовж стіни
            if (Physics.Linecast(pos[o], pos[k], out var h, collisionMask, QueryTriggerInteraction.Ignore))
                pos[k] = prev[k] = h.point + h.normal * radius * 2f;
            else
                pos[k] = prev[k] = start[k];
        }
    }

    void Collide()
    {
        for (int i = 1; i < points - 1; i++)
        {
            if ((pos[i] - prev[i]).sqrMagnitude > 1e-8f &&
                Physics.Linecast(prev[i], pos[i], out var hit, collisionMask, QueryTriggerInteraction.Ignore))
                pos[i] = hit.point + hit.normal * radius;

            if (Physics.Raycast(pos[i] + Vector3.up * 0.3f, Vector3.down, out var g, 0.3f + radius, collisionMask, QueryTriggerInteraction.Ignore)
                && pos[i].y < g.point.y + radius)
            {
                pos[i].y = g.point.y + radius;
                prev[i] = Vector3.Lerp(prev[i], pos[i], 0.6f); // тертя об підлогу
            }
        }
    }

    void OnGUI()
    {
        if (!IsTaut) return;
        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(Screen.height * 0.03f),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        GUI.Label(new Rect(0, Screen.height * 0.15f, Screen.width, Screen.height * 0.06f), "Шланг натягнувся!", style);
    }
}
