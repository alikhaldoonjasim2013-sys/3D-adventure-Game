using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>Spawns and recycles AI traffic around the player.</summary>
    public class TrafficManager : MonoBehaviour
    {
        public int VehicleMask { get; private set; }
        public int Count => cars.Count;

        RoadNetwork roads;
        Transform player;
        readonly List<TrafficCar> cars = new List<TrafficCar>();
        readonly Queue<TrafficCar> respawnQueue = new Queue<TrafficCar>();
        readonly Dictionary<Color, Material> paintCache = new Dictionary<Color, Material>();
        float recycleTimer;

        const float MaxDistance = 380f;

        public static TrafficManager Create(RoadNetwork roads, int count)
        {
            var go = new GameObject("Traffic");
            var tm = go.AddComponent<TrafficManager>();
            tm.roads = roads;
            tm.VehicleMask = (1 << CarBuilder.PlayerLayer) | (1 << CarBuilder.TrafficLayer);
            for (int i = 0; i < count; i++) tm.cars.Add(tm.BuildCar(i));
            foreach (var c in tm.cars)
            {
                tm.Respawn(c, Vector3.zero, 25f, 1e6f);
                Physics.SyncTransforms();
            }
            return tm;
        }

        public void SetPlayer(Transform t) => player = t;

        /// <summary>Moves any traffic within radius of a point elsewhere (used when the player spawns).</summary>
        public void ClearArea(Vector3 p, float radius)
        {
            foreach (var c in cars)
                if (Vector3.Distance(c.transform.position, p) < radius && !Respawn(c, p, radius + 30f, MaxDistance - 40f)) RequestRespawn(c);
            Physics.SyncTransforms();
        }

        TrafficCar BuildCar(int index)
        {
            var models = CarDatabase.TrafficModels;
            var model = models[Random.Range(0, models.Length)];
            var colors = CarDatabase.TrafficColors;
            Color col = colors[Random.Range(0, colors.Length)];
            if (!paintCache.TryGetValue(col, out var paint))
            {
                paint = MaterialLibrary.CarPaint("TrafficPaint", col, Random.Range(0.2f, 0.7f), 0.85f, false);
                paintCache[col] = paint;
            }

            var root = new GameObject("Traffic_" + model.name + "_" + index);
            root.transform.SetParent(transform, false);

            CarSpec.ParseTyre(model.tyre, out float r, out float w);
            float rim = CarSpec.RimRadius(model.tyre);
            float frontAxle = model.length * 0.5f - model.body.frontOverhang;
            float rearAxle = frontAxle - model.wheelbase;
            float track = model.width - w - 0.08f;
            var dims = new BodyDimensions
            {
                length = model.length, width = model.width, height = model.height,
                frontAxleZ = frontAxle, rearAxleZ = rearAxle,
                tyreRadiusFront = r, tyreRadiusRear = r, tyreWidthFront = w, tyreWidthRear = w,
                trackFront = track, trackRear = track, exhaustLayout = 0
            };
            var vis = CarBodyGenerator.Build(root.transform, model.body, dims, paint, true);

            var rimMat = MaterialLibrary.Lit("TrafficRim", new Color(0.5f, 0.5f, 0.52f), 0.6f, 1f);
            var wheels = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2, left = i % 2 == 0;
                var wgo = WheelMeshGenerator.Build(root.transform, "Wheel" + i, r, w, rim, 0, rimMat, left);
                wgo.transform.localPosition = new Vector3((left ? -1 : 1) * track * 0.5f, r, front ? frontAxle : rearAxle);
                wheels[i] = wgo.transform;
            }

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1500f;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.centerOfMass = new Vector3(0, 0.5f, 0);
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0, model.height * 0.5f + 0.05f, 0);
            box.size = new Vector3(model.width * 0.95f, model.height - 0.1f, model.length * 0.97f);

            var car = root.AddComponent<TrafficCar>();
            car.Initialize(this, roads, wheels, r, model.length, vis.taillight, vis.headlight);
            CarBuilder.SetLayerRecursive(root, CarBuilder.TrafficLayer);
            return car;
        }

        public void RequestRespawn(TrafficCar car)
        {
            if (!respawnQueue.Contains(car)) respawnQueue.Enqueue(car);
        }

        bool Respawn(TrafficCar car, Vector3 around, float minDist, float maxDist)
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                int i = Random.Range(0, roads.nodesX), j = Random.Range(0, roads.nodesZ);
                int dir = Random.Range(0, 4);
                if (!roads.HasRoad(i, j, dir)) continue;
                int lane = Random.Range(0, roads.lanesPerDirection);
                Vector3 start = roads.ExitPoint(i, j, dir, lane);
                float segLen = roads.spacing - roads.roadWidth - 6f;
                float s = Random.Range(0f, segLen - 8f);
                Vector3 p = start + RoadNetwork.DirVectors[dir] * s;
                float d = Vector3.Distance(p, around);
                if (d < minDist || d > maxDist) continue;
                if (Physics.CheckSphere(p + Vector3.up, 4.5f, VehicleMask, QueryTriggerInteraction.Ignore)) continue;
                if (player != null && IsVisible(p) && d < 200f) continue;
                car.Place(i, j, dir, lane, s);
                return true;
            }
            return false;
        }

        bool IsVisible(Vector3 p)
        {
            var cam = Camera.main;
            if (cam == null) return false;
            Vector3 vp = cam.WorldToViewportPoint(p);
            return vp.z > 0f && vp.x > -0.1f && vp.x < 1.1f && vp.y > -0.1f && vp.y < 1.1f;
        }

        void Update()
        {
            if (player == null) return;
            Vector3 pp = player.position;

            recycleTimer -= Time.deltaTime;
            if (recycleTimer <= 0f)
            {
                recycleTimer = 0.5f;
                foreach (var c in cars)
                {
                    if (Vector3.Distance(c.transform.position, pp) > MaxDistance) RequestRespawn(c);
                }
            }

            int budget = 3;
            int n = respawnQueue.Count;
            while (budget-- > 0 && n-- > 0)
            {
                var car = respawnQueue.Dequeue();
                if (car.Crashed && Vector3.Distance(car.transform.position, pp) < 50f && IsVisible(car.transform.position))
                {
                    respawnQueue.Enqueue(car);
                    continue;
                }
                if (!Respawn(car, pp, 90f, MaxDistance - 40f)) respawnQueue.Enqueue(car);
            }
        }
    }
}
