using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Spawns, simulates and recycles AI traffic around the player. Civilian cars are generic,
    /// unbranded body styles generated with the same procedural builder as the player cars.
    /// </summary>
    public sealed class TrafficManager : MonoBehaviour
    {
        public int TargetCount = 30;
        public float SpawnMin = 70f, SpawnMax = 330f, DespawnDistance = 430f;

        public RoadNetwork Network { get; private set; }
        public TrafficSignalSystem Signals { get; private set; }
        public VehicleController Player;
        public PhysicsMaterial SlideMaterial, WreckMaterial;
        public Material TailNormal, TailBrake, TailNight, HeadDay, HeadNight;
        public readonly List<TrafficCar> Wrecks = new List<TrafficCar>();

        readonly List<TrafficCar> _active = new List<TrafficCar>();
        readonly List<TrafficCar> _pool = new List<TrafficCar>();
        readonly List<Prototype> _prototypes = new List<Prototype>();
        readonly List<GameObject> _parked = new List<GameObject>();
        Material[] _palette;
        float _spawnTimer;
        bool _night;
        Transform _root;

        sealed class Prototype
        {
            public GameObject Template;
            public CarSpec Spec;
            public Material Paint;
        }

        public void Initialize(RoadNetwork network, TrafficSignalSystem signals, CityWorld world)
        {
            Network = network;
            Signals = signals;
            _root = transform;
            SlideMaterial = new PhysicsMaterial("TrafficSlide") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum, bounciness = 0.05f };
            WreckMaterial = new PhysicsMaterial("TrafficWreck") { dynamicFriction = 0.7f, staticFriction = 0.8f, frictionCombine = PhysicsMaterialCombine.Maximum, bounciness = 0.05f };
            TailNormal = MaterialLibrary.Emissive("TrafficTail", new Color(0.35f, 0.02f, 0.02f), new Color(0.3f, 0.005f, 0f) * 0.4f, 0.92f);
            TailBrake = MaterialLibrary.Emissive("TrafficBrake", new Color(0.35f, 0.02f, 0.02f), new Color(1f, 0.02f, 0.005f) * 8f, 0.92f);
            HeadDay = MaterialLibrary.Emissive("TrafficHead", new Color(0.9f, 0.9f, 0.92f), Color.white * 1.2f, 0.95f);
            Color[] colors =
            {
                new Color(0.92f, 0.92f, 0.9f), new Color(0.04f, 0.04f, 0.045f), new Color(0.55f, 0.56f, 0.58f), new Color(0.3f, 0.31f, 0.33f),
                new Color(0.62f, 0.05f, 0.05f), new Color(0.07f, 0.16f, 0.38f), new Color(0.75f, 0.75f, 0.73f), new Color(0.2f, 0.28f, 0.22f),
                new Color(0.95f, 0.75f, 0.1f), new Color(0.45f, 0.38f, 0.3f),
            };
            _palette = new Material[colors.Length];
            for (int i = 0; i < colors.Length; i++)
                _palette[i] = MaterialLibrary.CarPaint(new PaintOption("Traffic" + i, colors[i].r, colors[i].g, colors[i].b, i % 3 == 0 ? 0f : 0.6f));

            var protoRoot = new GameObject("TrafficPrototypes");
            protoRoot.transform.SetParent(transform, false);
            protoRoot.SetActive(false);
            foreach (var spec in GenericSpecs())
            {
                var vis = CarBodyBuilder.Build(spec, spec.paints[0], false, false, false);
                vis.Root.transform.SetParent(protoRoot.transform, false);
                foreach (var r in vis.Root.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == vis.HeadLamp) mats[m] = HeadDay;
                        if (mats[m] == vis.TailLamp) mats[m] = TailNormal;
                    }
                    r.sharedMaterials = mats;
                }
                _prototypes.Add(new Prototype { Template = vis.Root, Spec = spec, Paint = vis.Paint });
            }

            foreach (var spot in world.ParkingSpots)
                if (_parked.Count < 40) SpawnParked(spot);
        }

        /// <summary>Generic civilian vehicles (no real brands) for background traffic.</summary>
        static IEnumerable<CarSpec> GenericSpecs()
        {
            yield return Generic("Compact Sedan", 4.65f, 1.80f, 1.44f, 2.70f, 0.92f, new TireSize(215, 55, 17), new BodyDesign
            {
                style = BodyStyle.Sedan, frontOverhang = 0.92f, noseY = 0.62f, hoodFrontY = 0.78f, cowl = 0.34f, cowlY = 1.0f,
                roofFront = 0.46f, roofRear = 0.68f, deck = 0.84f, deckY = 1.05f, tailY = 1.04f, tailBottom = 0.36f, bumperBottom = 0.18f,
                frontFlat = 0.45f, frontRound = 0.55f, rearFlat = 0.6f, rearRound = 0.4f, cabinTop = 0.76f, doors = 4, bPillar = 0.56f,
                sideGlassStart = 0.37f, sideGlassEnd = 0.77f, grille = GrilleStyle.Wide, rims = RimStyle.Spokes, spokeCount = 5,
            }, 1400f);
            yield return Generic("Hatchback", 4.25f, 1.77f, 1.48f, 2.60f, 0.85f, new TireSize(205, 55, 16), new BodyDesign
            {
                style = BodyStyle.Hatchback, frontOverhang = 0.85f, noseY = 0.62f, hoodFrontY = 0.8f, cowl = 0.32f, cowlY = 1.02f,
                roofFront = 0.46f, roofRear = 0.84f, deck = 0.95f, deckY = 1.05f, tailY = 1.03f, tailBottom = 0.38f, bumperBottom = 0.18f,
                frontFlat = 0.45f, frontRound = 0.5f, rearFlat = 0.65f, rearRound = 0.3f, cabinTop = 0.78f, doors = 4, bPillar = 0.6f,
                sideGlassStart = 0.36f, sideGlassEnd = 0.86f, grille = GrilleStyle.Wide, rims = RimStyle.Spokes, spokeCount = 10,
            }, 1250f);
            yield return Generic("Crossover SUV", 4.65f, 1.86f, 1.68f, 2.70f, 0.95f, new TireSize(235, 60, 18), new BodyDesign
            {
                style = BodyStyle.Hatchback, frontOverhang = 0.95f, groundClearance = 0.19f, noseY = 0.78f, hoodFrontY = 0.95f, cowl = 0.32f, cowlY = 1.15f,
                roofFront = 0.44f, roofRear = 0.86f, deck = 0.96f, deckY = 1.18f, tailY = 1.15f, tailBottom = 0.45f, bumperBottom = 0.28f,
                frontFlat = 0.55f, frontRound = 0.45f, rearFlat = 0.7f, rearRound = 0.3f, cabinTop = 0.8f, doors = 4, bPillar = 0.57f,
                sideGlassStart = 0.35f, sideGlassEnd = 0.88f, grille = GrilleStyle.Trapezoid, rims = RimStyle.SplitSpokes, spokeCount = 5,
                frontHaunch = 0.02f, rearHaunch = 0.02f,
            }, 1650f);
            yield return Generic("Delivery Van", 5.30f, 2.02f, 2.30f, 3.30f, 0.95f, new TireSize(235, 65, 16), new BodyDesign
            {
                style = BodyStyle.BoxySUV, frontOverhang = 0.95f, groundClearance = 0.2f, noseY = 0.85f, hoodFrontY = 1.05f, cowl = 0.18f, cowlY = 1.2f,
                roofFront = 0.30f, roofRear = 0.99f, deck = 0.999f, deckY = 1.2f, tailY = 1.2f, tailBottom = 0.45f, bumperBottom = 0.3f,
                frontFlat = 0.7f, frontRound = 0.25f, rearFlat = 0.92f, rearRound = 0.06f, planExponent = 3.5f, cabinTop = 0.95f, doors = 2,
                sideGlassStart = 0.2f, sideGlassEnd = 0.33f, sideTuck = 0.02f, shoulderRound = 0.04f, grille = GrilleStyle.Wide, rims = RimStyle.Spokes, spokeCount = 6,
                headlights = HeadlightStyle.Rect, taillights = TaillightStyle.Vertical,
            }, 2100f);
            yield return Generic("Taxi Sedan", 4.85f, 1.83f, 1.47f, 2.78f, 0.95f, new TireSize(215, 60, 16), new BodyDesign
            {
                style = BodyStyle.Sedan, frontOverhang = 0.95f, noseY = 0.64f, hoodFrontY = 0.8f, cowl = 0.34f, cowlY = 1.02f,
                roofFront = 0.46f, roofRear = 0.69f, deck = 0.84f, deckY = 1.07f, tailY = 1.06f, tailBottom = 0.38f, bumperBottom = 0.18f,
                frontFlat = 0.5f, frontRound = 0.5f, rearFlat = 0.62f, rearRound = 0.38f, cabinTop = 0.77f, doors = 4, bPillar = 0.56f,
                sideGlassStart = 0.37f, sideGlassEnd = 0.78f, grille = GrilleStyle.Wide, rims = RimStyle.Spokes, spokeCount = 5,
            }, 1550f, new PaintOption("Taxi Yellow", 0.98f, 0.76f, 0.05f));
        }

        static CarSpec Generic(string name, float length, float width, float height, float wb, float frontOverhang, TireSize tire, BodyDesign d, float mass, PaintOption? paint = null)
        {
            d.frontOverhang = frontOverhang;
            return new CarSpec
            {
                id = "generic_" + name.ToLowerInvariant().Replace(" ", "_"),
                make = "Generic", model = name,
                lengthM = length, widthM = width, heightM = height, wheelbaseM = wb,
                trackFrontM = width - 0.26f, trackRearM = width - 0.26f,
                tireFront = tire, tireRear = tire, curbWeightKg = mass,
                paints = new[] { paint ?? new PaintOption("White", 0.9f, 0.9f, 0.9f) },
                design = d,
            };
        }

        // ------------------------------------------------------------------ spawning

        TrafficCar Acquire(out int protoIndex)
        {
            protoIndex = Random.Range(0, _prototypes.Count);
            // Taxis are common in the city; vans less so.
            if (_prototypes.Count >= 5 && Random.value < 0.25f) protoIndex = 4;
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i].PrototypeIndex == protoIndex)
                {
                    var c = _pool[i];
                    _pool.RemoveAt(i);
                    c.gameObject.SetActive(true);
                    return c;
                }
            return CreateCar(protoIndex, true);
        }

        TrafficCar CreateCar(int protoIndex, bool randomPaint)
        {
            var proto = _prototypes[protoIndex];
            var go = Instantiate(proto.Template, _root);
            go.SetActive(true);
            go.name = proto.Spec.model;
            go.layer = VehicleController.TrafficLayer;
            if (randomPaint && proto.Spec.model != "Taxi Sedan")
            {
                var paint = _palette[Random.Range(0, _palette.Length)];
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    bool changed = false;
                    for (int m = 0; m < mats.Length; m++)
                        if (mats[m] == proto.Paint) { mats[m] = paint; changed = true; }
                    if (changed) r.sharedMaterials = mats;
                }
            }
            var spec = proto.Spec;
            var box = go.AddComponent<BoxCollider>();
            float h = spec.heightM;
            box.center = new Vector3(0f, h * 0.5f, 0f);
            box.size = new Vector3(spec.widthM * 0.96f, h, spec.lengthM * 0.98f);
            var pivots = new Transform[4];
            var spins = new Transform[4];
            var wheels = go.transform.Find("Wheels");
            string[] names = { "WheelFL", "WheelFR", "WheelRL", "WheelRR" };
            for (int i = 0; i < 4 && wheels != null; i++)
            {
                pivots[i] = wheels.Find(names[i]);
                if (pivots[i] != null) spins[i] = pivots[i].Find("Spin");
            }
            MeshRenderer tail = null;
            var tailT = go.transform.Find("Body/TailLamps");
            if (tailT != null) tail = tailT.GetComponent<MeshRenderer>();
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = spec.curbWeightKg + 150f;
            var car = go.AddComponent<TrafficCar>();
            car.PrototypeIndex = protoIndex;
            // Centre the body on the lane position (the builder puts the origin mid-wheelbase).
            car.Setup(this, pivots, spins, spec.lengthM, spec.wheelbaseM, spec.tireFront.Radius, rb.mass, tail);
            rb.centerOfMass = new Vector3(0f, 0.55f, 0f);
            return car;
        }

        void SpawnParked(Pose spot)
        {
            int idx = Random.Range(0, Mathf.Min(3, _prototypes.Count));
            var car = CreateCar(idx, true);
            car.enabled = false;
            var go = car.gameObject;
            go.name = "Parked " + _prototypes[idx].Spec.model;
            go.transform.SetPositionAndRotation(spot.position, spot.rotation);
            var rb = go.GetComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.constraints = RigidbodyConstraints.None;
            go.GetComponent<BoxCollider>().sharedMaterial = WreckMaterial;
            rb.Sleep();
            _parked.Add(go);
        }

        void TrySpawn()
        {
            if (Player == null || Network == null || Network.SpawnLanes.Count == 0) return;
            Vector3 pp = Player.Body.position;
            Vector3 pf = Player.transform.forward;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var lane = Network.SpawnLanes[Random.Range(0, Network.SpawnLanes.Count)];
                float s = Random.Range(6f, Mathf.Max(7f, lane.Length - 8f));
                Vector3 pos = lane.PointAt(s);
                float d = Vector3.Distance(pos, pp);
                if (d < SpawnMin || d > SpawnMax) continue;
                // Avoid popping in right in front of the player.
                if (d < 140f && Vector3.Dot((pos - pp).normalized, pf) > 0.6f) continue;
                bool clear = true;
                foreach (var c in lane.Cars)
                {
                    float gap = Mathf.Abs(c.S - s);
                    if (lane.Closed) gap = Mathf.Min(gap, lane.Length - gap);
                    if (gap < 18f) { clear = false; break; }
                }
                if (!clear) continue;
                int idx;
                var car = Acquire(out idx);
                car.Place(lane, s, lane.SpeedLimit * 0.8f);
                _active.Add(car);
                return;
            }
        }

        void Recycle(TrafficCar car)
        {
            car.Remove();
            _active.Remove(car);
            Wrecks.Remove(car);
            car.gameObject.SetActive(false);
            _pool.Add(car);
        }

        public void RegisterWreck(TrafficCar car)
        {
            if (!Wrecks.Contains(car)) Wrecks.Add(car);
        }

        public void ClearAll()
        {
            for (int i = _active.Count - 1; i >= 0; i--) Recycle(_active[i]);
        }

        public void SetNight(bool night)
        {
            _night = night;
            MaterialLibrary.SetEmission(HeadDay, night ? new Color(1f, 0.97f, 0.9f) * 7f : Color.white * 1.2f);
            MaterialLibrary.SetEmission(TailNormal, night ? new Color(1f, 0.02f, 0.005f) * 2f : new Color(0.3f, 0.005f, 0f) * 0.4f);
        }

        void FixedUpdate()
        {
            if (Network == null) return;
            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < _active.Count; i++) _active[i].Simulate(dt, Player);
        }

        void Update()
        {
            if (Network == null || Player == null) return;
            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer <= 0f)
            {
                _spawnTimer = 0.25f;
                if (_active.Count < TargetCount) TrySpawn();
                Vector3 pp = Player.Body.position;
                for (int i = _active.Count - 1; i >= 0; i--)
                {
                    var c = _active[i];
                    float d = Vector3.Distance(c.transform.position, pp);
                    bool far = d > DespawnDistance;
                    bool oldWreck = c.Wrecked && c.WreckTime > 20f && d > 60f;
                    bool lost = c.transform.position.y < -20f;
                    if (far || oldWreck || lost) Recycle(c);
                }
            }
        }
    }
}
