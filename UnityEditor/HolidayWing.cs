// The Christmas house: a separate three-storey modern family house east of First Ave's house
// (RescueKilo), reached through the house's top-floor back window (Zoe_Group/Group_Window/Window_1 (2),
// x 50.5, z 8, opening y 11.0-13.9) and an enclosed bridge that steps down into the new house's
// second floor. Built by Embr > Holiday > Make First Ave Christmas (step "Christmas house"); every run
// starts from a fresh copy of RescueKilo, and old generated cottage/wing meshes are deleted first.
//
// Embr is built big (doors 2 x 4 m, beds 4 x 4 m), so the house uses the same scale: 4.8 m storeys,
// 22 x 18 m footprint in the east yard (x 57.5..79.5, z 2..20), stone foundation, ground floor y 4.2,
// floors at 9.0 and 13.8, roof ridge along x at 22.8. A U-shaped stair core (x 66..70.6, z 9.3..16.3)
// links all three floors; a corridor ("spine", z 6.8..9.3) runs east-west on the upper floors and
// lines up with the bridge.
//
//   Ground: open-plan living room (fireplace, tree, sofa) + kitchen/dining (island, table) with a
//     walk-in pantry behind closet doors (client); entry with the front door and porch; office with a
//     closet behind closet doors (bonus cash); games room (piano, sofa, TV); laundry; back door.
//   Second (bridge level): bedroom, family bathroom, kids' room, master bedroom with an ensuite
//     (client behind the shower wall) and a walk-in closet, craft room; long south balcony.
//   Third: gift-wrapping room with a nook (client), bathroom, study with a closet (bonus cash),
//     guest bedroom with storage, attic playroom.
//   Fire: 2 starters (games room, attic playroom), each > 15 m from every client. Cells are kept
//   inside the house and bridge.
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using EmbrCustomMaps;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static partial class HolidayMapTools
{
    // ---- layout (world metres) ----
    const float AX0 = 57.5f, AX1 = 79.5f;       // west / east outer faces
    const float AZ0 = 2.0f, AZ1 = 20.0f;        // south / north outer faces
    const float F0 = 4.2f, F1 = 9.0f, F2 = 13.8f, TOP = 18.6f;   // floors; ceiling slab TOP-0.2..TOP
    const float WALL = 0.2f, PART = 0.15f;
    const float RIDGE = 22.8f, RIDGEZ = 11.0f;   // ridge runs along x
    const float SP0 = 6.8f, SP1 = 9.3f;          // spine corridor walls (upper floors)
    const float CX0 = 66.0f, CX1 = 70.6f, CZN = 16.3f;          // stair core walls
    const float WX0 = 66.15f, WX1 = 70.45f, WZ0 = 9.3f, WZ1 = 16.15f;  // stair well
    const float LANDZ = 13.6f;                   // flights run z 9.3 <-> 13.6, landing 13.6..16.15
    // bridge
    const float BX0 = 51.05f, BXL = 52.5f, BX1 = 57.6f;
    const float BZ0 = 6.6f, BZ1 = 9.4f;
    const float BFLOOR = 11.0f, BHEIGHT = 3.4f;

    static int terrainLayer = 10;
    static MaterialProperties wallProps;
    static Transform wing;
    static readonly Dictionary<string, Material> sceneMats = new Dictionary<string, Material>();
    static readonly List<KeyValuePair<GameObject, Vector3>> plugsFor = new List<KeyValuePair<GameObject, Vector3>>();
    static readonly List<Bounds> blocked = new List<Bounds>();
    static Material ceiling, siding, trimWhite, stone, wood, woodDark, roofMat, carpet, hardwood, lino, tile, drywall, porcelain;
    static int pieceId;
    static Material papHallCache;

    static readonly Vector3[] ClientSpots = { new Vector3(58.35f, F0, 19.15f), new Vector3(58.35f, F1, 19.15f), new Vector3(58.45f, F2, 2.95f) };
    static readonly float[] ClientYaw = { 135f, 135f, 45f };
    static readonly Vector3[] CashSpots = { new Vector3(78.6f, F0 + 0.45f, 2.85f), new Vector3(78.6f, F2 + 0.45f, 2.85f) };
    static readonly Vector3[] StarterSpots = { new Vector3(77.6f, F0 + 0.8f, 12.0f), new Vector3(77.0f, F2 + 0.8f, 17.5f) };

    class Opening
    {
        public float along, width, bottom, top;
        public Opening(float along, float width, float bottom, float top) { this.along = along; this.width = width; this.bottom = bottom; this.top = top; }
    }

    static Transform Prefab(string file)
    {
        foreach (var folder in new[] { "Props/Static", "Props/Physics", "Props/Physics/Unimplemented", "Hazards" })
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Networked Resources/" + folder + "/" + file + ".prefab");
            if (go != null) return go.transform;
        }
        Warn("Prefab '" + file + "' not found.");
        return null;
    }

    static void BuildWing(Scene scene, Transform parent)
    {
        Physics.SyncTransforms();
        var mission = Object.FindObjectOfType<Mission>();
        var rescue = mission as RescueMission;
        var grid = Object.FindObjectOfType<FireGridManager>();
        if (rescue == null || grid == null) { Warn("No RescueMission or FireGridManager; skipping the Christmas house."); return; }

        int removed = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Mesh", new[] { Root + "/Meshes" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string file = System.IO.Path.GetFileName(path);
            if (file.StartsWith("Holiday_Wing") || file.StartsWith("Holiday_Annex")) { AssetDatabase.DeleteAsset(path); removed++; }
        }
        if (removed > 0) Log("Removed " + removed + " meshes from the previous wing/cottage.");

        int L = LayerMask.NameToLayer("Terrain");
        terrainLayer = L >= 0 ? L : 10;
        CollectSceneMaterials(scene);
        wallProps = FindWallProperties(scene);
        plugsFor.Clear();
        blocked.Clear();
        pieceId = 0;
        foreach (var c in ClientSpots) blocked.Add(new Bounds(c + Vector3.up * 1f, new Vector3(1.4f, 2f, 1.4f)));
        foreach (var c in CashSpots) blocked.Add(new Bounds(c, new Vector3(1.0f, 1.0f, 1.0f)));
        foreach (var c in StarterSpots) blocked.Add(new Bounds(c, new Vector3(0.8f, 1.6f, 0.8f)));

        wing = new GameObject("ChristmasHouse").transform;
        wing.SetParent(parent, false);

        // ---- materials ----
        siding = SidingMaterial();
        trimWhite = Mat("TrimWhite", new Color(0.93f, 0.92f, 0.88f), Look.Toon);
        porcelain = Mat("Porcelain", new Color(0.92f, 0.93f, 0.94f), Look.Toon);
        ceiling = CeilingMaterial();
        stone = SceneMat("Brick_D_01", new Color(0.5f, 0.45f, 0.4f));
        wood = SceneMat("Wood_D_07", new Color(0.55f, 0.38f, 0.25f));
        woodDark = Mat("WoodDark", new Color(0.36f, 0.22f, 0.13f), Look.Toon);
        roofMat = SceneMat("Roof_D_01", new Color(0.35f, 0.3f, 0.3f));
        carpet = SceneMat("Carpet_D_04", new Color(0.6f, 0.2f, 0.2f));
        hardwood = SceneMat("Hardwood Floor_D_02", new Color(0.55f, 0.35f, 0.2f));
        lino = SceneMat("Linoleum Floor_D_01", new Color(0.8f, 0.8f, 0.75f));
        tile = Mat("BathTile", new Color(0.78f, 0.86f, 0.88f), Look.Toon);
        drywall = SceneMat("Drywall_D_01", new Color(0.9f, 0.9f, 0.88f));
        Material papLiving = SceneMat("Wallpaper_D_02", new Color(0.85f, 0.8f, 0.7f));
        Material papKitchen = SceneMat("Wallpaper_D_01", new Color(0.85f, 0.85f, 0.75f));
        Material papHall = SceneMat("Wallpaper_D_04", new Color(0.8f, 0.78f, 0.7f));
        papHallCache = papHall;
        Material papGreen = SceneMat("Wallpaper_D_03", new Color(0.8f, 0.85f, 0.75f));
        Material papRose = SceneMat("Wallpaper_D_05", new Color(0.85f, 0.75f, 0.75f));

        // ---- sources ----
        var doorSrc = AllInScene<Transform>(scene).FirstOrDefault(t => t.name == "Wood Door" && t.parent != null && t.parent.name.StartsWith("Group_Wood Door") && t.gameObject.activeInHierarchy);
        var closetSrc = Prefab("Closet Door_2") ?? doorSrc;
        var winSrc = AllInScene<Transform>(scene).FirstOrDefault(t => t.name == "Window_1" && t.parent != null && t.parent.name == "Group_Window");
        var houseWindow = AllInScene<Transform>(scene).FirstOrDefault(t => t.name == "Window_1 (2)" && t.parent != null && t.parent.name == "Group_Window");
        if (houseWindow != null) plugsFor.Add(new KeyValuePair<GameObject, Vector3>(houseWindow.gameObject, Vector3.right));
        Log("Christmas house: doors from " + (doorSrc != null ? PathOf(doorSrc) : "(none)") + ", closet doors from " + (closetSrc != null ? closetSrc.name : "(none)") +
            ", windows from " + (winSrc != null ? PathOf(winSrc) : "(none)") + ", bridge window " + (houseWindow != null ? PathOf(houseWindow) : "(not found)"));
        ClearBridgeWindow(scene);

        // ---- foundation ----
        BoxPiece("Annex Foundation", new Vector3((AX0 + AX1) / 2f, (0.6f + F0) / 2f, (AZ0 + AZ1) / 2f), Quaternion.identity,
                 new Vector3(AX1 - AX0, F0 - 0.6f, AZ1 - AZ0), n => n.y > 0.5f ? 0 : 1, new[] { hardwood, stone }, true, terrainLayer);

        float iW = AX0 + WALL, iE = AX1 - WALL, iS = AZ0 + WALL, iN = AZ1 - WALL;
        float wS = AZ0 + WALL / 2f, wN = AZ1 - WALL / 2f, wW = AX0 + WALL / 2f, wE = AX1 - WALL / 2f;
        // floor finishes (visual)
        FloorFinish(new Vector3(iW, F0, 11.1f), new Vector3(CX0, F0, iN), lino);             // kitchen
        FloorFinish(new Vector3(CX1, F0, 14.6f), new Vector3(iE, F0, iN), lino);             // laundry
        FloorFinish(new Vector3(CX0, F1, iS), new Vector3(CX1, F1, SP0), tile);              // bathroom (2nd)
        FloorFinish(new Vector3(iW, F1, 15.85f), new Vector3(61.7f, F1, iN), tile);          // ensuite
        FloorFinish(new Vector3(CX0, F2, iS), new Vector3(CX1, F2, SP0), tile);              // bathroom (3rd)

        // ================================================================ outside walls
        var g = Openings(); var u = Openings(); var t3 = Openings();   // per floor: S, N, W, E
        // ground
        Door(doorSrc, "Front", true, new Vector3(68.3f, F0, wS), Vector3.back, g[0]);
        Door(doorSrc, "Back", true, new Vector3(68.3f, F0, wN), Vector3.forward, g[1]);
        Window(winSrc, "LivingS1", new Vector3(59.9f, F0, wS), Vector3.back, g[0]);
        Window(winSrc, "LivingS2", new Vector3(61.5f, F0, wS), Vector3.back, g[0]);
        Window(winSrc, "LivingS3", new Vector3(63.8f, F0, wS), Vector3.back, g[0]);
        Window(winSrc, "OfficeS", new Vector3(73.0f, F0, wS), Vector3.back, g[0]);
        Window(winSrc, "KitchenN", new Vector3(64.6f, F0, wN), Vector3.forward, g[1]);
        Window(winSrc, "LaundryN", new Vector3(76.5f, F0, wN), Vector3.forward, g[1]);
        Window(winSrc, "KitchenW", new Vector3(wW, F0, 13.4f), Vector3.left, g[2]);
        Window(winSrc, "OfficeE", new Vector3(wE, F0, 7.4f), Vector3.right, g[3]);
        Window(winSrc, "GamesE", new Vector3(wE, F0, 12.0f), Vector3.right, g[3]);
        // second (bridge level)
        u[2].Add(new Opening(8.05f, 2.2f, F1, F1 + 3.3f));   // archway from the bridge
        Door(doorSrc, "BalconyBed2", true, new Vector3(60.4f, F1, wS), Vector3.back, u[0]);
        Door(doorSrc, "BalconyKids", true, new Vector3(74.2f, F1, wS), Vector3.back, u[0]);
        Window(winSrc, "Bed2S", new Vector3(63.6f, F1, wS), Vector3.back, u[0]);
        Window(winSrc, "Bath2S", new Vector3(68.3f, F1, wS), Vector3.back, u[0]);
        Window(winSrc, "KidsS", new Vector3(77.4f, F1, wS), Vector3.back, u[0]);
        Window(winSrc, "MasterW", new Vector3(wW, F1, 12.6f), Vector3.left, u[2]);
        Window(winSrc, "CraftN1", new Vector3(74.0f, F1, wN), Vector3.forward, u[1]);
        Window(winSrc, "CraftN2", new Vector3(76.6f, F1, wN), Vector3.forward, u[1]);
        Window(winSrc, "CraftE", new Vector3(wE, F1, 14.0f), Vector3.right, u[3]);
        // third
        Window(winSrc, "GiftS", new Vector3(62.8f, F2, wS), Vector3.back, t3[0]);
        Window(winSrc, "Bath3S", new Vector3(68.3f, F2, wS), Vector3.back, t3[0]);
        Window(winSrc, "StudyS", new Vector3(73.0f, F2, wS), Vector3.back, t3[0]);
        Window(winSrc, "GuestW", new Vector3(wW, F2, 11.0f), Vector3.left, t3[2]);
        Window(winSrc, "AtticN", new Vector3(75.0f, F2, wN), Vector3.forward, t3[1]);
        Window(winSrc, "AtticE", new Vector3(wE, F2, 14.0f), Vector3.right, t3[3]);
        Window(winSrc, "WestGable", new Vector3(wW, F2, 15.0f), Vector3.left, t3[2]);

        var floors = new[] { new[] { F0, F1 }, new[] { F1, F2 }, new[] { F2, TOP } };
        var ops = new[] { g, u, t3 };
        string[] fl = { "G", "2", "3" };
        for (int f = 0; f < 3; f++)
        {
            float y0 = floors[f][0], y1 = floors[f][1];
            WallX("Annex S " + fl[f], wS, AX0, AX1, y0, y1, ops[f][0], Vector3.forward, f == 0 ? papLiving : papGreen, siding);
            WallX("Annex N " + fl[f], wN, AX0, AX1, y0, y1, ops[f][1], Vector3.back, f == 0 ? papKitchen : papRose, siding);
            WallZ("Annex W " + fl[f], wW, AZ0 + WALL, AZ1 - WALL, y0, y1, ops[f][2], Vector3.right, f == 0 ? papLiving : papHall, siding);
            WallZ("Annex E " + fl[f], wE, AZ0 + WALL, AZ1 - WALL, y0, y1, ops[f][3], Vector3.left, papHall, siding);
        }

        // ================================================================ slabs
        foreach (float fy in new[] { F1, F2 })
        {
            Slab("Annex Floor A", new Vector3(iW, fy - 0.2f, iS), new Vector3(WX0, fy, iN), carpet, ceiling);
            Slab("Annex Floor B", new Vector3(WX1, fy - 0.2f, iS), new Vector3(iE, fy, iN), carpet, ceiling);
            Slab("Annex Floor C", new Vector3(WX0, fy - 0.2f, iS), new Vector3(WX1, fy, WZ0), carpet, ceiling);
            Slab("Annex Floor D", new Vector3(WX0, fy - 0.2f, WZ1), new Vector3(WX1, fy, iN), carpet, ceiling);
        }
        Slab("Annex Ceiling", new Vector3(AX0, TOP - 0.2f, AZ0), new Vector3(AX1, TOP, AZ1), ceiling, ceiling);

        // ================================================================ stair core (all floors)
        BuildStairCore();

        // ================================================================ ground floor
        // living | kitchen: wide opening
        WallX("Living-Kitchen", 11.0f, iW, CX0, F0, F1, new List<Opening> { new Opening(62.1f, 5.0f, F0, F0 + 4.0f) }, Vector3.forward, papKitchen, papLiving, PART);
        // walk-in pantry (closet doors) in the kitchen's north-west corner
        var gp = new List<Opening>();
        Door(closetSrc, "Pantry", false, new Vector3(59.95f, F0, 16.3f), Vector3.back, gp);
        WallX("Pantry S", 16.3f, iW, 62.2f, F0, F1, gp, Vector3.forward, drywall, papKitchen, PART);
        WallZ("Pantry E", 62.2f, 16.3f, iN, F0, F1, new List<Opening>(), Vector3.left, drywall, papKitchen, PART);
        // kitchen | north hall: archway
        WallZ("Kitchen-NorthHall", CX0, CZN, iN, F0, F1, new List<Opening> { new Opening(18.05f, 2.4f, F0, F0 + 4.0f) }, Vector3.left, papKitchen, papHall, PART);
        // entry / north hall | east rooms
        var ge = new List<Opening>();
        Door(doorSrc, "Office", false, new Vector3(CX1, F0, 8.05f), Vector3.right, ge);
        Door(doorSrc, "Laundry", false, new Vector3(CX1, F0, 18.05f), Vector3.right, ge);
        WallZ("East Rooms W", CX1, iS, iN, F0, F1, ge, Vector3.left, papHall, papHall, PART);
        // office | games room, games room | laundry
        var go = new List<Opening>();
        Door(doorSrc, "Games", false, new Vector3(75.0f, F0, SP1), Vector3.forward, go);
        WallX("Office-Games", SP1, CX1, iE, F0, F1, go, Vector3.back, papHall, papGreen, PART);
        WallX("Games-Laundry", 14.5f, CX1, iE, F0, F1, new List<Opening>(), Vector3.back, papGreen, papKitchen, PART);
        // office closet (closet doors)
        var gc = new List<Opening>();
        Door(closetSrc, "OfficeCloset", false, new Vector3(77.3f, F0, 5.2f), Vector3.forward, gc);
        WallX("OfficeCloset N", 5.2f, 75.3f, iE, F0, F1, gc, Vector3.back, drywall, papHall, PART);
        WallZ("OfficeCloset W", 75.3f, iS, 5.2f, F0, F1, new List<Opening>(), Vector3.right, drywall, papHall, PART);

        // ================================================================ second floor (bridge level)
        BuildSpine(F1, F2, new[] { 61.0f, 68.3f, 72.5f }, new[] { 60.0f, 72.5f }, doorSrc, papHall, papGreen, papRose);
        WallZ("Bed2-Bath2", CX0, iS, SP0, F1, F2, new List<Opening>(), Vector3.left, papGreen, tile, PART);
        WallZ("Bath2-Kids", CX1, iS, SP0, F1, F2, new List<Opening>(), Vector3.right, papGreen, tile, PART);
        WallZ("Master-Core", CX0, SP1, CZN, F1, F2, new List<Opening>(), Vector3.left, papRose, papHall, PART);
        // walk-in closet behind the stair core, closet doors from the master bedroom
        var uw = new List<Opening>();
        Door(closetSrc, "WalkIn", false, new Vector3(CX0, F1, 18.05f), Vector3.left, uw, 0.85f);
        WallZ("Master-WalkIn", CX0, CZN, iN, F1, F2, uw, Vector3.left, papRose, drywall, PART);
        WallZ("WalkIn-Craft", CX1, SP1, iN, F1, F2, new List<Opening>(), Vector3.right, drywall, papHall, PART);
        // ensuite in the master's north-west corner, shower wall inside
        var ue = new List<Opening>();
        Door(doorSrc, "Ensuite", false, new Vector3(60.6f, F1, 15.8f), Vector3.back, ue);
        WallX("Ensuite S", 15.8f, iW, 61.7f, F1, F2, ue, Vector3.forward, tile, papRose, PART);
        WallZ("Ensuite E", 61.7f, 15.8f, iN, F1, F2, new List<Opening>(), Vector3.left, tile, papRose, PART);
        ShowerWall(new Vector3(iW, F1, 17.8f), 60.2f);

        // ================================================================ third floor
        BuildSpine(F2, TOP, new[] { 64.0f, 68.3f, 72.5f }, new[] { 61.6f, 72.5f }, doorSrc, papHall, papGreen, papRose);
        WallZ("Gift-Bath3", CX0, iS, SP0, F2, TOP, new List<Opening>(), Vector3.left, papGreen, tile, PART);
        WallZ("Bath3-Study", CX1, iS, SP0, F2, TOP, new List<Opening>(), Vector3.right, papHall, tile, PART);
        WallZ("Guest-Core", CX0, SP1, CZN, F2, TOP, new List<Opening>(), Vector3.left, papRose, papHall, PART);
        var tg = new List<Opening>();
        Door(doorSrc, "Storage", false, new Vector3(CX0, F2, 18.05f), Vector3.left, tg);
        WallZ("Guest-Storage", CX0, CZN, iN, F2, TOP, tg, Vector3.left, papRose, drywall, PART);
        WallZ("Storage-Attic", CX1, SP1, iN, F2, TOP, new List<Opening>(), Vector3.right, drywall, papHall, PART);
        // nook in the gift room's south-west corner
        WallZ("Gift Nook", 60.6f, iS, 5.0f, F2, TOP, new List<Opening>(), Vector3.right, papGreen, papGreen, PART);
        // study closet (closet doors) at the study's east end
        var tc = new List<Opening>();
        Door(closetSrc, "StudyCloset", false, new Vector3(75.3f, F2, 4.5f), Vector3.left, tc);
        WallZ("StudyCloset W", 75.3f, iS, SP0, F2, TOP, tc, Vector3.right, drywall, papHall, PART);
        // well railing on the third floor (the west flight below is open)
        BuildRail("WellRail", new Vector3(WX0, F2, WZ0 + 0.05f), new Vector3(68.35f, F2, WZ0 + 0.05f), trimWhite, false);

        // ================================================================ roof, chimney, porch, balcony, bridge
        BuildRoof();
        BuildChimneyAndFireplace();
        BuildPorchAndBalcony();
        BuildBridge();

        // ================================================================ lights
        foreach (var lp in new[]
        {
            new Vector3(62f, F1 - 0.8f, 6.5f), new Vector3(62f, F1 - 0.8f, 15f), new Vector3(68.3f, F1 - 0.8f, 4.5f), new Vector3(68.3f, F1 - 0.8f, 18f),
            new Vector3(75f, F1 - 0.8f, 5.5f), new Vector3(75f, F1 - 0.8f, 12f), new Vector3(75f, F1 - 0.8f, 17f),
            new Vector3(62f, F2 - 0.8f, 4.5f), new Vector3(68.3f, F2 - 0.8f, 4.5f), new Vector3(75f, F2 - 0.8f, 4.5f), new Vector3(64f, F2 - 0.8f, 8f),
            new Vector3(62.5f, F2 - 0.8f, 13f), new Vector3(59.5f, F2 - 0.8f, 18f), new Vector3(75f, F2 - 0.8f, 14.5f), new Vector3(68.3f, F2 - 0.8f, 18f),
            new Vector3(62f, TOP - 0.8f, 4.5f), new Vector3(68.3f, TOP - 0.8f, 4.5f), new Vector3(75f, TOP - 0.8f, 4.5f), new Vector3(68f, TOP - 0.8f, 8f),
            new Vector3(62.5f, TOP - 0.8f, 14f), new Vector3(75f, TOP - 0.8f, 14.5f), new Vector3(68.3f, TOP - 0.8f, 12.5f), new Vector3(54.5f, 13.0f, 8.0f),
        }) RoomLight(lp, 7.5f);

        // ================================================================ furniture, gameplay
        Furnish(scene);
        AddClients(rescue);
        AddBonusCash(scene);
        AddFireStarters(mission);
        Physics.SyncTransforms();
        AddWingFireCells(grid, mission);
    }

    static List<Opening>[] Openings() { return new[] { new List<Opening>(), new List<Opening>(), new List<Opening>(), new List<Opening>() }; }

    static void FloorFinish(Vector3 a, Vector3 b, Material m)
    {
        BoxPiece("FloorFinish", new Vector3((a.x + b.x) / 2f, a.y + 0.006f, (a.z + b.z) / 2f), Quaternion.identity, new Vector3(Mathf.Abs(b.x - a.x), 0.01f, Mathf.Abs(b.z - a.z)), n => 0, new[] { m }, false, 0, false);
    }

    // The upper-floor corridor: walls at z SP0 (doors to the south rooms) and SP1 (doors to the north
    // rooms, west and east of the stair core, which opens onto the corridor).
    static void BuildSpine(float y0, float y1, float[] southDoors, float[] northDoors, Transform doorSrc, Material hall, Material south, Material north)
    {
        float iW = AX0 + WALL, iE = AX1 - WALL;
        var s = new List<Opening>();
        foreach (var x in southDoors) Door(doorSrc, "S" + x.ToString("0"), false, new Vector3(x, y0, SP0), Vector3.back, s);
        WallX("Spine S", SP0, iW, iE, y0, y1, s, Vector3.forward, hall, south, PART);
        var nw = new List<Opening>(); var ne = new List<Opening>();
        foreach (var x in northDoors) Door(doorSrc, "N" + x.ToString("0"), false, new Vector3(x, y0, SP1), Vector3.forward, x < CX0 ? nw : ne);
        WallX("Spine N W", SP1, iW, CX0, y0, y1, nw, Vector3.back, hall, north, PART);
        WallX("Spine N E", SP1, CX1, iE, y0, y1, ne, Vector3.back, hall, north, PART);
    }

    // U-shaped stairs in the core: per floor a west flight north to a half landing, an east flight
    // back south to the next floor. Walls x CX0 / CX1 / z CZN on every floor, a newel wall between
    // the flights, and the core open to the corridor on its south side.
    static void BuildStairCore()
    {
        // the core's west wall on the ground floor (elsewhere the rooms around the core build it)
        WallZ("Core W", CX0, WZ0, CZN, F0, F1, new List<Opening>(), Vector3.right, wood, papHallCache, PART);
        foreach (var y in new[] { F0, F1, F2 })
            WallX("Core N", CZN, CX0, CX1, y, y == F2 ? TOP : (y == F0 ? F1 : F2), new List<Opening>(), Vector3.back, wood, drywall, PART);
        var core = new[] { F0, F1, F2 };
        for (int f = 0; f < 2; f++)
        {
            float y0 = core[f], y1 = core[f + 1], ym = (y0 + y1) / 2f;
            Flight("Flight W", WX0, 68.2f, WZ0, LANDZ, y0, ym, 12);
            Slab("Stair Landing", new Vector3(WX0, ym - 0.25f, LANDZ), new Vector3(WX1, ym, WZ1), wood, ceiling);
            Flight("Flight E", 68.4f, WX1, LANDZ, WZ0, ym, y1, 12);
            WallZ("Newel", 68.3f, WZ0, LANDZ, y0, y1 + (f == 1 ? 1.1f : 0f), new List<Opening>(), Vector3.right, wood, wood, 0.1f);
        }
    }

    // One straight flight from (zs, ys) to (ze, ye) between x0..x1: treads with a runner, a sloped
    // underside, and an invisible ramp to walk on.
    static void Flight(string name, float x0, float x1, float zs, float ze, float ys, float ye, int steps)
    {
        float dir = Mathf.Sign(ze - zs), run = Mathf.Abs(ze - zs) / steps, rise = (ye - ys) / steps, w = x1 - x0, xc = (x0 + x1) / 2f;
        var treads = new List<KeyValuePair<Mesh, Matrix4x4>>();
        var runner = new List<KeyValuePair<Mesh, Matrix4x4>>();
        for (int i = 0; i < steps; i++)
        {
            float top = ys + rise * (i + 1), zc = zs + dir * run * (i + 0.5f);
            float under = ys + rise * i - 0.35f;
            treads.Add(new KeyValuePair<Mesh, Matrix4x4>(MeshKit.Box(new Vector3(w, top - under, run + 0.02f)), Matrix4x4.Translate(new Vector3(xc, (top + under) / 2f, zc))));
            runner.Add(new KeyValuePair<Mesh, Matrix4x4>(MeshKit.Box(new Vector3(w * 0.6f, 0.012f, run + 0.02f)), Matrix4x4.Translate(new Vector3(xc, top + 0.006f, zc))));
        }
        MeshObject(name, wing, SaveMesh(MeshKit.Combine(name, treads), "Holiday_Annex_" + Safe(name) + "_" + (++pieceId)), wood);
        MeshObject(name + " Runner", wing, SaveMesh(MeshKit.Combine(name + "R", runner), "Holiday_Annex_" + Safe(name) + "_R_" + (++pieceId)), carpet, false);
        Ramp(name + " Collision", new Vector3(xc, ys, zs), new Vector3(xc, ye, ze), w);
    }

    // Shower enclosure: tiled lower wall, frosted glass panel in a chrome frame up to the ceiling
    // (it hides the client behind it), tray and a shower head.
    static void ShowerWall(Vector3 westEnd, float eastX)
    {
        float len = eastX - westEnd.x, xc = (westEnd.x + eastX) / 2f, y = westEnd.y, h = 4.6f;
        var chrome = Mat("Chrome", new Color(0.78f, 0.8f, 0.83f), Look.Toon);
        BoxPiece("Shower Lower Wall", new Vector3(xc, y + 0.6f, westEnd.z), Quaternion.identity, new Vector3(len, 1.2f, 0.16f), nn => 0, new[] { tile }, true, terrainLayer);
        BoxPiece("Shower Glass", new Vector3(xc, y + 1.2f + (h - 1.2f) / 2f, westEnd.z), Quaternion.identity, new Vector3(len, h - 1.2f, 0.06f),
                 nn => 0, new[] { Mat("FrostedGlass", new Color(0.78f, 0.88f, 0.93f), Look.Toon) }, true, terrainLayer);
        BoxPiece("Shower Frame", new Vector3(eastX - 0.04f, y + h / 2f, westEnd.z), Quaternion.identity, new Vector3(0.08f, h, 0.12f), nn => 0, new[] { chrome }, false, 0, false);
        BoxPiece("Shower Frame", new Vector3(xc, y + 1.22f, westEnd.z), Quaternion.identity, new Vector3(len, 0.06f, 0.12f), nn => 0, new[] { chrome }, false, 0, false);
        for (int i = 1; i < 3; i++)
            BoxPiece("Shower Frame", new Vector3(westEnd.x + len * i / 3f, y + 1.2f + (h - 1.2f) / 2f, westEnd.z), Quaternion.identity, new Vector3(0.05f, h - 1.2f, 0.1f), nn => 0, new[] { chrome }, false, 0, false);
        BoxPiece("Shower Tray", new Vector3(xc, y + 0.04f, westEnd.z + 1.0f), Quaternion.identity, new Vector3(len, 0.08f, 1.8f), nn => 0, new[] { tile }, false, 0, false);
        BoxPiece("Shower Pipe", new Vector3(westEnd.x + 0.08f, y + 2.6f, westEnd.z + 1.0f), Quaternion.identity, new Vector3(0.06f, 1.4f, 0.06f), nn => 0, new[] { chrome }, false, 0, false);
        BoxPiece("Shower Head", new Vector3(westEnd.x + 0.3f, y + 3.3f, westEnd.z + 1.0f), Quaternion.identity, new Vector3(0.4f, 0.06f, 0.3f), nn => 0, new[] { chrome }, false, 0, false);
    }

    // Ceilings face away from the sun, which Embr's toon shader mostly lights from, so without baked
    // lighting they render black: give them a softly self-lit off-white instead.
    static Material CeilingMaterial()
    {
        var m = new Material(Shader.Find("Standard")) { name = "Holiday_Ceiling" };
        m.color = new Color(0.86f, 0.84f, 0.8f);
        m.SetFloat("_Glossiness", 0f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", new Color(0.46f, 0.43f, 0.39f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        SaveAsset(m, Root + "/Materials/Holiday_Ceiling.mat");
        return m;
    }

    // A wooden storage crate (static, so it can't end up stuck on a wall or tipped over).
    static void Crate(Vector3 floor, float size, float yaw)
    {
        var rot = Quaternion.Euler(0f, yaw, 0f);
        var lid = Mat("CrateDark", new Color(0.45f, 0.3f, 0.18f), Look.Toon);
        BoxPiece("Crate", floor + Vector3.up * size / 2f, rot, Vector3.one * size, nn => 0, new[] { wood }, false, 0);
        foreach (float sy in new[] { 0.06f, size - 0.06f })
            BoxPiece("CrateBand", floor + Vector3.up * sy, rot, new Vector3(size + 0.03f, 0.1f, size + 0.03f), nn => 0, new[] { lid }, false, 0, false);
        blocked.Add(new Bounds(floor + Vector3.up * size / 2f, Vector3.one * size * 1.45f));
    }

    // Clothes rail with hanging clothes along a wall (walk-in closets).
    static void ClothesRail(Vector3 a, Vector3 b, Vector3 outFromWall)
    {
        var chrome = Mat("Chrome", new Color(0.78f, 0.8f, 0.83f), Look.Toon);
        Vector3 d = b - a; float len = d.magnitude; Vector3 dir = d / len;
        var rot = Quaternion.LookRotation(dir, Vector3.up);
        Vector3 off = outFromWall * 0.45f;
        BoxPiece("Clothes Rail", (a + b) / 2f + off + Vector3.up * 2.6f, rot, new Vector3(0.05f, 0.05f, len), nn => 0, new[] { chrome }, false, 0, false);
        BoxPiece("Closet Shelf", (a + b) / 2f + off * 0.9f + Vector3.up * 3.0f, rot, new Vector3(0.9f, 0.06f, len), nn => 0, new[] { trimWhite }, false, 0, false);
        Color[] cols = { new Color(0.7f, 0.12f, 0.12f), new Color(0.15f, 0.4f, 0.25f), new Color(0.9f, 0.88f, 0.8f), new Color(0.2f, 0.3f, 0.55f), new Color(0.35f, 0.3f, 0.28f) };
        int n = Mathf.FloorToInt(len / 0.28f);
        for (int i = 0; i < n; i++)
        {
            Vector3 p = a + dir * (0.2f + i * 0.28f) + off + Vector3.up * (1.95f + (i % 3) * 0.08f);
            float hgt = 1.2f - (i % 3) * 0.15f;
            BoxPiece("Garment", p, rot, new Vector3(0.75f, hgt, 0.1f), nn => 0, new[] { Mat("Cloth_" + (i % cols.Length), cols[(i * 7) % cols.Length], Look.Toon) }, false, 0, false);
        }
        for (int i = 0; i < Mathf.FloorToInt(len / 0.9f); i++)
            Present(a + dir * (0.5f + i * 0.9f) + off * 0.9f + Vector3.up * 3.03f, new Vector3(0.55f, 0.35f, 0.45f), cols[i % cols.Length], new Color(0.95f, 0.85f, 0.3f), 0f);
    }

    // The house's back window (the bridge's entrance): the nightstand and vase under it go, and a
    // wide step is added inside so players can walk up to the sill and through standing up.
    static void ClearBridgeWindow(Scene scene)
    {
        int gone = 0;
        foreach (var t in AllInScene<Transform>(scene).Where(t => t.parent != null && t.parent.name == "PhysicsProps" && (t.name == "Nightstand" || t.name == "Vase")).ToList())
        {
            var p = t.position;
            if (p.x > 48.5f && p.x < 50.5f && p.z > 6.8f && p.z < 9.2f && p.y > 9.5f && p.y < 12.5f) { Object.DestroyImmediate(t.gameObject); gone++; }
        }
        BoxPiece("Ground_BridgeStep", new Vector3(49.3f, 10.0f + 0.25f, 8.0f), Quaternion.identity, new Vector3(1.0f, 0.5f, 2.2f), n => 0, new[] { wood }, true, terrainLayer);
        Log("Bridge window: removed " + gone + " props from under it and added a step inside the house (y 10.5).");
    }

    // Washer and dryer (visual + collider): white cubes with round dark doors.
    static void Appliance(Vector3 floor, string name, Color door)
    {
        BoxPiece(name, floor + Vector3.up * 0.8f, Quaternion.identity, new Vector3(1.4f, 1.6f, 1.3f), nn => 0, new[] { porcelain }, false, 0);
        var ring = MeshObject(name + " Door", wing, SaveMesh(MeshKit.Cylinder(0.42f, 0.06f, 20), "Holiday_Annex_ApplianceDoor_" + (++pieceId)), Mat("ApplianceDoor_" + ColorUtility.ToHtmlStringRGB(door), door, Look.Shiny), false);
        ring.transform.position = floor + new Vector3(0f, 0.75f, -0.66f);
        ring.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        BoxPiece(name + " Panel", floor + new Vector3(0f, 1.5f, -0.62f), Quaternion.identity, new Vector3(1.3f, 0.12f, 0.06f), nn => 0, new[] { Mat("PanelGrey", new Color(0.5f, 0.52f, 0.55f), Look.Toon) }, false, 0, false);
        blocked.Add(new Bounds(floor + Vector3.up * 0.8f, new Vector3(1.5f, 1.6f, 1.4f)));
    }

    // Bathtub against a wall (white shell, water-blue inside).
    static void Bathtub(Vector3 centreFloor, bool alongX)
    {
        Vector3 size = alongX ? new Vector3(3.2f, 1.0f, 1.6f) : new Vector3(1.6f, 1.0f, 3.2f);
        BoxPiece("Bathtub", centreFloor + Vector3.up * 0.5f, Quaternion.identity, size, nn => 0, new[] { porcelain }, false, 0);
        BoxPiece("BathWater", centreFloor + Vector3.up * 0.98f, Quaternion.identity, size - new Vector3(0.3f, 0f, 0.3f) + new Vector3(0f, -0.95f, 0f), nn => 0, new[] { Mat("BathWater", new Color(0.55f, 0.75f, 0.85f), Look.Shiny) }, false, 0, false);
        blocked.Add(new Bounds(centreFloor + Vector3.up * 0.5f, size + new Vector3(0.1f, 0f, 0.1f)));
    }

    // ------------------------------------------------------------------ materials

    static Material SidingMaterial()
    {
        // red board-and-batten siding: vertical boards every 0.3 m with darker battens
        const int n = 256;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int b = x % 32;
                float shade = b < 3 ? 0.62f : (b < 5 ? 0.8f : 1f);
                float grain = 0.95f + 0.05f * Mathf.PerlinNoise(x * 0.05f, y * 0.4f);
                px[y * n + x] = new Color32((byte)(158 * shade * grain), (byte)(34 * shade * grain), (byte)(30 * shade * grain), 255);
            }
        tex.SetPixels32(px);
        tex.Apply();
        string path = Root + "/Textures/Holiday_Siding_Red.png";
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.sRGBTexture = true;
        ti.SaveAndReimport();
        var t2 = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        Material m;
        if (toonTemplate != null)
        {
            m = Object.Instantiate(toonTemplate);
            SetTextureSlot(m, "_Albedo", t2);
            SetTextureSlot(m, "_EmissionMap", null);
            m.DisableKeyword("_EMISSION_ON");
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
        }
        else m = new Material(Shader.Find("Standard")) { mainTexture = t2 };
        m.name = "Holiday_SidingRed";
        SaveAsset(m, Root + "/Materials/Holiday_SidingRed.mat");
        return m;
    }

    static void CollectSceneMaterials(Scene scene)
    {
        sceneMats.Clear();
        foreach (var r in AllInScene<Renderer>(scene))
            foreach (var m in r.sharedMaterials)
                if (m != null && !sceneMats.ContainsKey(m.name)) sceneMats[m.name] = m;
    }

    static Material SceneMat(string name, Color fallback)
    {
        Material m;
        if (sceneMats.TryGetValue(name, out m)) return m;
        var guid = AssetDatabase.FindAssets(name + " t:Material").FirstOrDefault(g => System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g)) == name);
        if (guid != null) return AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
        Warn("Material '" + name + "' not found; using a plain colour.");
        return Mat("Annex_" + name, fallback, Look.Toon);
    }

    // The MaterialProperties most used by the house's Terrain/Cube walls.
    static MaterialProperties FindWallProperties(Scene scene)
    {
        var props = AllInScene<MaterialProperties>(scene)
            .Where(p => p.flammableMaterial != null && p.gameObject.layer == terrainLayer && p.name.StartsWith("Cube"))
            .ToList();
        if (props.Count == 0) props = AllInScene<MaterialProperties>(scene).Where(p => p.flammableMaterial != null).ToList();
        return props.GroupBy(p => p.flammableMaterial).OrderByDescending(g => g.Count()).Select(g => g.First()).FirstOrDefault();
    }

    // ------------------------------------------------------------------ building blocks

    // A box with per-face materials (submeshOf(world normal) picks the slot) and world-scaled UVs.
    static GameObject BoxPiece(string name, Vector3 centre, Quaternion rot, Vector3 size, System.Func<Vector3, int> submeshOf,
                               Material[] mats, bool terrainCollider, int layer, bool collider = true)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
        var subs = new List<int>[mats.Length];
        for (int i = 0; i < subs.Length; i++) subs[i] = new List<int>();
        Vector3 h = size * 0.5f;
        Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (var nn in normals)
        {
            Vector3 u = Mathf.Abs(nn.y) > 0.5f ? Vector3.right : Vector3.up;
            Vector3 w = Vector3.Cross(nn, u);
            Vector3 c = Vector3.Scale(nn, h), du = Vector3.Scale(u, h), dw = Vector3.Scale(w, h);
            int b = v.Count;
            foreach (var p in new[] { c - du - dw, c + du - dw, c + du + dw, c - du + dw })
            {
                v.Add(p); n.Add(nn);
                float su = Vector3.Dot(p, u) / 2.5f, sv = Vector3.Dot(p, w) / 2.5f;
                uv.Add(Mathf.Abs(nn.y) > 0.5f ? new Vector2(su, sv) : new Vector2(sv, su));
            }
            int s = Mathf.Clamp(submeshOf(rot * nn), 0, mats.Length - 1);
            subs[s].AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
        }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
        mesh.subMeshCount = mats.Length;
        for (int i = 0; i < mats.Length; i++) mesh.SetTriangles(subs[i], i);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        SaveMesh(mesh, "Holiday_Annex_" + Safe(name) + "_" + (++pieceId));

        var go = new GameObject(name);
        go.transform.SetParent(wing, false);
        go.transform.position = centre;
        go.transform.rotation = rot;
        go.layer = layer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats;
        if (collider) go.AddComponent<BoxCollider>().size = size;
        if (terrainCollider && wallProps != null)
            EditorUtility.CopySerialized(wallProps, go.AddComponent<MaterialProperties>());
        return go;
    }

    // A solid from a triangle list (world space), two materials split by facing.
    static GameObject Solid(string name, List<Vector3> tris, System.Func<Vector3, int> submeshOf, Material[] mats, bool terrain)
    {
        Vector3 c = Vector3.zero;
        foreach (var p in tris) c += p;
        c /= tris.Count;
        var lists = new List<Vector3>[mats.Length];
        for (int i = 0; i < lists.Length; i++) lists[i] = new List<Vector3>();
        for (int i = 0; i + 2 < tris.Count; i += 3)
        {
            Vector3 a = tris[i] - c, b = tris[i + 1] - c, d = tris[i + 2] - c;
            Vector3 nrm = Vector3.Cross(b - a, d - a);
            if (Vector3.Dot(nrm, (a + b + d) / 3f) < 0f) { var t = b; b = d; d = t; nrm = -nrm; }
            int s = Mathf.Clamp(submeshOf(nrm.normalized), 0, mats.Length - 1);
            lists[s].Add(a); lists[s].Add(b); lists[s].Add(d);
        }
        // combine the per-material faceted meshes as submeshes
        var parts = new CombineInstance[mats.Length];
        for (int i = 0; i < mats.Length; i++)
            parts[i] = new CombineInstance { mesh = MeshKit.Faceted(name + i, lists[i]), transform = Matrix4x4.identity };
        var mesh = new Mesh { name = name };
        mesh.CombineMeshes(parts, false, false);
        mesh.RecalculateBounds();
        SaveMesh(mesh, "Holiday_Annex_" + Safe(name) + "_" + (++pieceId));
        var go = new GameObject(name);
        go.transform.SetParent(wing, false);
        go.transform.position = c;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        var mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;
        mc.convex = true;
        if (terrain)
        {
            go.layer = terrainLayer;
            if (wallProps != null) EditorUtility.CopySerialized(wallProps, go.AddComponent<MaterialProperties>());
        }
        return go;
    }

    static void WallX(string name, float z, float x0, float x1, float y0, float y1, List<Opening> openings, Vector3 inward,
                      Material inside, Material outside, float thick = WALL)
    {
        foreach (var r in WallRects(Mathf.Min(x0, x1), Mathf.Max(x0, x1), y0, y1, openings))
            BoxPiece(name, new Vector3((r.x + r.xMax) / 2f, (r.y + r.yMax) / 2f, z), Quaternion.identity,
                     new Vector3(r.width, r.height, thick), nn => Vector3.Dot(nn, inward) > 0.5f ? 0 : 1, new[] { inside, outside }, true, terrainLayer);
    }

    static void WallZ(string name, float x, float z0, float z1, float y0, float y1, List<Opening> openings, Vector3 inward,
                      Material inside, Material outside, float thick = WALL)
    {
        foreach (var r in WallRects(Mathf.Min(z0, z1), Mathf.Max(z0, z1), y0, y1, openings))
            BoxPiece(name, new Vector3(x, (r.y + r.yMax) / 2f, (r.x + r.xMax) / 2f), Quaternion.identity,
                     new Vector3(thick, r.height, r.width), nn => Vector3.Dot(nn, inward) > 0.5f ? 0 : 1, new[] { inside, outside }, true, terrainLayer);
    }

    static List<Rect> WallRects(float a0, float a1, float y0, float y1, List<Opening> openings)
    {
        var rects = new List<Rect>();
        float cursor = a0;
        foreach (var o in openings.OrderBy(o => o.along))
        {
            float l = Mathf.Max(a0, o.along - o.width / 2f), r = Mathf.Min(a1, o.along + o.width / 2f);
            if (r <= l) continue;
            if (l - cursor > 0.01f) rects.Add(Rect.MinMaxRect(cursor, y0, l, y1));
            if (o.bottom - y0 > 0.01f) rects.Add(Rect.MinMaxRect(l, y0, r, Mathf.Min(o.bottom, y1)));
            if (y1 - o.top > 0.01f) rects.Add(Rect.MinMaxRect(l, Mathf.Max(o.top, y0), r, y1));
            cursor = Mathf.Max(cursor, r);
        }
        if (a1 - cursor > 0.01f) rects.Add(Rect.MinMaxRect(cursor, y0, a1, y1));
        return rects;
    }

    static void Slab(string name, Vector3 a, Vector3 b, Material top, Material bottom)
    {
        Vector3 min = Vector3.Min(a, b), max = Vector3.Max(a, b);
        BoxPiece(name, (min + max) / 2f, Quaternion.identity, max - min, nn => nn.y > 0.5f ? 0 : 1, new[] { top, bottom }, true, terrainLayer);
    }

    static readonly HashSet<string> oddRenderers = new HashSet<string>();

    // Bounds of what you actually see: mesh renderers only, ignoring effect meshes (water, fire,
    // smoke, sparks) and any renderer far bigger than the rest (some props carry a huge hidden one).
    static Bounds RenderBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>()
            .Where(r => r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer))
            .Where(r => !new[] { "particle", "fire", "water", "smoke", "spark", "splash", "steam", "drip" }.Any(w => r.name.ToLowerInvariant().Contains(w)))
            .ToList();
        var sane = rs.Where(r => r.bounds.size.x < 6.5f && r.bounds.size.y < 6.5f && r.bounds.size.z < 6.5f).ToList();
        if (sane.Count > 0 && sane.Count < rs.Count)
            foreach (var r in rs.Except(sane))
                if (oddRenderers.Add(go.name.Split(' ')[0] + "/" + r.name)) Log("  ignoring oversized renderer " + r.name + " " + r.bounds.size.ToString("0.0") + " on " + go.name);
        if (sane.Count > 0) rs = sane;
        if (rs.Count == 0) return new Bounds(go.transform.position, Vector3.one);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // Copies the house's door, turns it to sit in the wall (thin side along wallNormal), stands it
    // on `at.y` centred on `at`, adds white casing on both faces and records the opening.
    static void Door(Transform source, string name, bool exterior, Vector3 at, Vector3 wallNormal, List<Opening> openings, float scale = 1f)
    {
        if (source == null) { Warn("No door to copy for " + name); return; }
        var copy = Object.Instantiate(source.gameObject, wing);
        copy.name = source.name + " (Cottage " + name + ")";
        copy.transform.position = source.position;
        copy.transform.rotation = source.rotation;
        copy.transform.localScale = source.lossyScale * scale;
        bool wantThinX = Mathf.Abs(wallNormal.x) > 0.5f;
        Bounds b = RenderBounds(copy);
        if ((b.size.x < b.size.z) != wantThinX)
        {
            copy.transform.RotateAround(b.center, Vector3.up, 90f);
            b = RenderBounds(copy);
        }
        copy.transform.position += new Vector3(at.x, at.y + b.size.y / 2f + 0.005f, at.z) - b.center;
        b = RenderBounds(copy);
        if (exterior) plugsFor.Add(new KeyValuePair<GameObject, Vector3>(copy, wallNormal));
        bool alongX = !wantThinX;
        float width = (alongX ? b.size.x : b.size.z) + 0.03f;
        openings.Add(new Opening(alongX ? b.center.x : b.center.z, width, at.y - 0.02f, b.max.y + 0.015f));
        Casing(at, alongX, width, at.y, b.max.y, WALL, false);
        blocked.Add(new Bounds(new Vector3(alongX ? b.center.x : at.x, at.y + 2f, alongX ? at.z : b.center.z), alongX ? new Vector3(width + 0.3f, 4f, 3.4f) : new Vector3(3.4f, 4f, width + 0.3f)));
    }

    // A window: a copy of the house's breakable window glass scaled to 1.2 x 1.4 m, sill 0.95 m
    // above the floor, with white casing, a cross mullion and a sill.
    static void Window(Transform source, string name, Vector3 at, Vector3 wallNormal, List<Opening> openings)
    {
        const float W = 1.3f, H = 2.4f, SILL = 1.1f;
        bool alongX = Mathf.Abs(wallNormal.x) < 0.5f;
        float bottom = at.y + SILL, top = bottom + H;
        Vector3 centre = new Vector3(at.x, (bottom + top) / 2f, at.z);
        if (source != null)
        {
            var holder = new GameObject("Window (Cottage " + name + ")");
            holder.transform.SetParent(wing, false);
            var copy = Object.Instantiate(source.gameObject, holder.transform);
            copy.name = source.name;
            copy.transform.position = source.position;
            copy.transform.rotation = source.rotation;
            copy.transform.localScale = source.lossyScale;
            Bounds b = RenderBounds(copy);
            if ((b.size.x < b.size.z) != !alongX)
            {
                copy.transform.RotateAround(b.center, Vector3.up, 90f);
                b = RenderBounds(copy);
            }
            holder.transform.position = b.center;
            copy.transform.SetParent(null, true);
            holder.transform.position = b.center;
            copy.transform.SetParent(holder.transform, true);
            float sw = W / Mathf.Max(0.05f, alongX ? b.size.x : b.size.z), sh = H / Mathf.Max(0.05f, b.size.y);
            float st = Mathf.Min(1f, (WALL * 0.8f) / Mathf.Max(0.02f, alongX ? b.size.z : b.size.x));
            holder.transform.localScale = alongX ? new Vector3(sw, sh, st) : new Vector3(st, sh, sw);
            holder.transform.position = centre;
            plugsFor.Add(new KeyValuePair<GameObject, Vector3>(holder, wallNormal));
        }
        openings.Add(new Opening(alongX ? at.x : at.z, W + 0.02f, bottom - 0.01f, top + 0.01f));
        Casing(at, alongX, W + 0.02f, bottom, top, WALL, true);
        blocked.Add(new Bounds(new Vector3(at.x, (bottom + top) / 2f, at.z), alongX ? new Vector3(W + 0.2f, H, 1.4f) : new Vector3(1.4f, H, W + 0.2f)));
        // cross mullion (thin, both faces)
        Vector3 axis = alongX ? Vector3.right : Vector3.forward;
        Vector3 depth = alongX ? new Vector3(0f, 0f, WALL + 0.02f) : new Vector3(WALL + 0.02f, 0f, 0f);
        Vector3 c = new Vector3(at.x, (bottom + top) / 2f, at.z);
        BoxPiece("Mullion", c, Quaternion.identity, (alongX ? new Vector3(0.05f, H, 0f) : new Vector3(0f, H, 0.05f)) + depth * 0.3f, nn => 0, new[] { trimWhite }, false, 0, false);
        BoxPiece("Mullion", c, Quaternion.identity, (alongX ? new Vector3(W, 0.05f, 0f) : new Vector3(0f, 0.05f, W)) + depth * 0.3f, nn => 0, new[] { trimWhite }, false, 0, false);
    }

    static void Casing(Vector3 at, bool alongX, float width, float bottom, float top, float wallThick, bool sill)
    {
        Vector3 axis = alongX ? Vector3.right : Vector3.forward;
        Vector3 line = new Vector3(at.x, 0f, at.z);
        float depth = wallThick + 0.08f;
        float half = width / 2f + 0.05f;
        float h = top - bottom;
        Vector3 sizeSide = alongX ? new Vector3(0.1f, h + 0.1f, depth) : new Vector3(depth, h + 0.1f, 0.1f);
        Vector3 sizeTop = alongX ? new Vector3(width + 0.2f, 0.1f, depth) : new Vector3(depth, 0.1f, width + 0.2f);
        float mid = bottom + h / 2f;
        BoxPiece("Casing", line + axis * half + Vector3.up * mid, Quaternion.identity, sizeSide, nn => 0, new[] { trimWhite }, false, 0, false);
        BoxPiece("Casing", line - axis * half + Vector3.up * mid, Quaternion.identity, sizeSide, nn => 0, new[] { trimWhite }, false, 0, false);
        BoxPiece("Casing", line + Vector3.up * (top + 0.05f), Quaternion.identity, sizeTop, nn => 0, new[] { trimWhite }, false, 0, false);
        if (sill)
            BoxPiece("Sill", line + Vector3.up * (bottom - 0.05f), Quaternion.identity, sizeTop + (alongX ? new Vector3(0, 0, 0.1f) : new Vector3(0.1f, 0, 0)), nn => 0, new[] { trimWhite }, false, 0, false);
    }

    // Stairs from zBottom (floor y0) to zTop (floor y1) between x0..x1 (either direction along z):
    // wooden treads with a carpet runner, the solid under them, and an invisible ramp to walk on.
    static void BuildStairsZ(float x0, float x1, float zBottom, float zTop, float y0, float y1, int steps)
    {
        float dir = Mathf.Sign(zTop - zBottom);
        float rise = (y1 - y0) / steps, run = Mathf.Abs(zTop - zBottom) / steps, w = x1 - x0, xc = (x0 + x1) / 2f;
        var treads = new List<KeyValuePair<Mesh, Matrix4x4>>();
        var runner = new List<KeyValuePair<Mesh, Matrix4x4>>();
        var tread = MeshKit.Box(new Vector3(w, 0.06f, run + 0.03f));
        var strip = MeshKit.Box(new Vector3(w * 0.55f, 0.012f, run + 0.03f));
        var riser = MeshKit.Box(new Vector3(w * 0.55f, rise, 0.012f));
        for (int i = 0; i < steps; i++)
        {
            float topY = y0 + rise * (i + 1), zc = zBottom + dir * run * (i + 0.5f);
            treads.Add(new KeyValuePair<Mesh, Matrix4x4>(tread, Matrix4x4.Translate(new Vector3(xc, topY - 0.03f, zc))));
            runner.Add(new KeyValuePair<Mesh, Matrix4x4>(strip, Matrix4x4.Translate(new Vector3(xc, topY + 0.006f, zc))));
            runner.Add(new KeyValuePair<Mesh, Matrix4x4>(riser, Matrix4x4.Translate(new Vector3(xc, topY - rise / 2f, zBottom + dir * (run * i - 0.006f)))));
            float hgt = topY - 0.06f - y0;
            if (hgt > 0.01f)
                treads.Add(new KeyValuePair<Mesh, Matrix4x4>(MeshKit.Box(new Vector3(w, hgt, run + 0.01f)), Matrix4x4.Translate(new Vector3(xc, y0 + hgt / 2f, zc))));
        }
        MeshObject("Stairs", wing, SaveMesh(MeshKit.Combine("AnnexStairs", treads), "Holiday_Annex_Stairs"), wood);
        MeshObject("StairRunner", wing, SaveMesh(MeshKit.Combine("AnnexRunner", runner), "Holiday_Annex_StairRunner"), carpet, false);
        Ramp("StairCollision", new Vector3(xc, y0, zBottom), new Vector3(xc, y1, zTop), w);
    }

    static void Ramp(string name, Vector3 bottom, Vector3 top, float width)
    {
        Vector3 dir = top - bottom;
        var ramp = new GameObject(name);
        ramp.transform.SetParent(wing, false);
        ramp.transform.position = (bottom + top) / 2f - Vector3.up * 0.06f;
        ramp.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        ramp.AddComponent<BoxCollider>().size = new Vector3(width, 0.12f, dir.magnitude + 0.3f);
    }

    // Railing from a to b (floor level), 1 m high, with an invisible blocking wall. Rails named
    // "... Gutter" get string lights from the string-lights step.
    static void BuildRail(string name, Vector3 a, Vector3 b, Material mat, bool lights)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.05f) return;
        Vector3 dir = d / len;
        var rot = Quaternion.LookRotation(dir, Vector3.up);
        int posts = Mathf.Max(2, Mathf.CeilToInt(len / 1.2f) + 1);
        for (int i = 0; i < posts; i++)
            BoxPiece(name + "Post", a + dir * (len * i / (posts - 1)) + Vector3.up * 0.5f, rot, new Vector3(0.09f, 1.0f, 0.09f), nn => 0, new[] { mat }, false, 0, false);
        BoxPiece(name + (lights ? " Gutter" : "Top"), (a + b) / 2f + Vector3.up * 1.0f, rot, new Vector3(0.11f, 0.06f, len + 0.08f), nn => 0, new[] { mat }, false, 0, false);
        BoxPiece(name + "Low", (a + b) / 2f + Vector3.up * 0.12f, rot, new Vector3(0.07f, 0.05f, len), nn => 0, new[] { mat }, false, 0, false);
        int bal = Mathf.CeilToInt(len / 0.15f);
        var spindle = MeshKit.Box(new Vector3(0.04f, 0.83f, 0.04f));
        var parts = new List<KeyValuePair<Mesh, Matrix4x4>>();
        for (int i = 1; i < bal; i++)
            parts.Add(new KeyValuePair<Mesh, Matrix4x4>(spindle, Matrix4x4.Translate(a + dir * (len * i / bal) + Vector3.up * 0.56f)));
        if (parts.Count > 0)
            MeshObject(name + "Spindles", wing, SaveMesh(MeshKit.Combine("Spindles", parts), "Holiday_Annex_" + Safe(name) + "_Spindles_" + (++pieceId)), mat, false);
        var block = new GameObject(name + "Block");
        block.transform.SetParent(wing, false);
        block.transform.position = (a + b) / 2f + Vector3.up * 0.6f;
        block.transform.rotation = rot;
        block.AddComponent<BoxCollider>().size = new Vector3(0.12f, 1.2f, len);
    }

    static void RoomLight(Vector3 pos, float range)
    {
        var go = new GameObject("CottageLight");
        go.transform.SetParent(wing, false);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(1f, 0.74f, 0.48f); l.range = range; l.intensity = 1.15f; l.shadows = LightShadows.None;
    }

    // ------------------------------------------------------------------ roof, chimney, porch

    static List<Vector3> SwapXZ(List<Vector3> tris)
    {
        return tris.Select(v => new Vector3(v.z, v.y, v.x)).ToList();
    }

    // Gable roof, ridge along x at z RIDGEZ; gables on the west and east walls.
    static void BuildRoof()
    {
        const float eaveY = TOP - 0.05f, over = 0.6f;
        float half = RIDGEZ - AZ0, pitch = (RIDGE - eaveY) / half;
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 eave = new Vector3(0f, eaveY - over * pitch, side < 0 ? AZ0 - over : AZ1 + over);
            Vector3 ridge = new Vector3(0f, RIDGE, RIDGEZ);
            Vector3 dir = ridge - eave;
            Vector3 up = Vector3.Cross(Vector3.right, dir.normalized);
            if (up.y < 0f) up = -up;
            var rot = Quaternion.LookRotation(dir.normalized, up);
            Vector3 mid = (eave + ridge) / 2f;
            BoxPiece("Annex Roof " + (side < 0 ? "S" : "N"), new Vector3((AX0 + AX1) / 2f, mid.y + 0.12f, mid.z), rot,
                     new Vector3(AX1 - AX0 + 2f * over, 0.26f, dir.magnitude + 0.1f), nn => nn.y > 0.3f ? 0 : 1, new[] { roofMat, woodDark }, false, 0);
            BoxPiece("Annex Eave Gutter", new Vector3((AX0 + AX1) / 2f, eave.y - 0.05f, eave.z), Quaternion.identity, new Vector3(AX1 - AX0 + 2f * over, 0.14f, 0.14f), nn => 0, new[] { trimWhite }, false, 0, false);
        }
        foreach (float x in new[] { AX0 + 0.1f, AX1 - 0.1f })
        {
            var tris = SwapXZ(MeshKit.PrismTriangles(new[] { new Vector2(AZ0, TOP), new Vector2(AZ1, TOP), new Vector2(RIDGEZ, RIDGE - 0.05f) }, x - 0.1f, x + 0.1f));
            Solid("Gable", tris, nn => 0, new[] { siding }, false);
            // round attic window
            var vent = MeshObject("GableWindow", wing, SaveMesh(MeshKit.Cylinder(0.8f, 0.05f, 16), "Holiday_Annex_GableWindow_" + (++pieceId)), Mat("NightGlass", new Color(0.18f, 0.26f, 0.38f), Look.Toon), false);
            vent.transform.position = new Vector3(x + (x < 60f ? -0.12f : 0.12f), TOP + 1.8f, RIDGEZ);
            vent.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
            var rim = MeshObject("GableWindowRim", wing, SaveMesh(MeshKit.Torus(0.8f, 0.1f, 20, 8), "Holiday_Annex_GableRim_" + (++pieceId)), trimWhite, false);
            rim.transform.position = vent.transform.position;
            rim.transform.rotation = vent.transform.rotation;
        }
        BoxPiece("RidgeCap", new Vector3((AX0 + AX1) / 2f, RIDGE + 0.24f, RIDGEZ), Quaternion.identity, new Vector3(AX1 - AX0 + 1.2f, 0.16f, 0.4f), nn => 0, new[] { trimWhite }, false, 0, false);
        // corner boards
        foreach (float x in new[] { AX0 - 0.05f, AX1 + 0.05f })
            foreach (float z in new[] { AZ0 - 0.05f, AZ1 + 0.05f })
                BoxPiece("CornerBoard", new Vector3(x, (0.8f + TOP) / 2f, z), Quaternion.identity, new Vector3(0.3f, TOP - 0.8f, 0.3f), nn => 0, new[] { trimWhite }, false, 0, false);
        // band boards between the floors
        foreach (float y in new[] { F1 - 0.1f, F2 - 0.1f })
        {
            BoxPiece("BandBoard", new Vector3((AX0 + AX1) / 2f, y, AZ0 - 0.05f), Quaternion.identity, new Vector3(AX1 - AX0 + 0.2f, 0.25f, 0.12f), nn => 0, new[] { trimWhite }, false, 0, false);
            BoxPiece("BandBoard", new Vector3((AX0 + AX1) / 2f, y, AZ1 + 0.05f), Quaternion.identity, new Vector3(AX1 - AX0 + 0.2f, 0.25f, 0.12f), nn => 0, new[] { trimWhite }, false, 0, false);
            BoxPiece("BandBoard", new Vector3(AX1 + 0.05f, y, (AZ0 + AZ1) / 2f), Quaternion.identity, new Vector3(0.12f, 0.25f, AZ1 - AZ0 + 0.2f), nn => 0, new[] { trimWhite }, false, 0, false);
        }
    }

    static void BuildChimneyAndFireplace()
    {
        float cz = 4.6f;
        BoxPiece("Chimney", new Vector3(AX0 - 0.55f, (0.8f + RIDGE - 0.6f) / 2f, cz), Quaternion.identity, new Vector3(1.1f, RIDGE - 0.6f - 0.8f, 1.6f), nn => 0, new[] { stone }, true, terrainLayer);
        BoxPiece("ChimneyCap", new Vector3(AX0 - 0.55f, RIDGE - 0.54f, cz), Quaternion.identity, new Vector3(1.25f, 0.12f, 1.75f), nn => 0, new[] { woodDark }, false, 0, false);
        float fx = AX0 + WALL;
        BoxPiece("Fireplace", new Vector3(fx + 0.45f, F0 + 1.0f, cz), Quaternion.identity, new Vector3(0.9f, 2.0f, 2.6f), nn => 0, new[] { stone }, false, 0);
        BoxPiece("Firebox", new Vector3(fx + 0.89f, F0 + 0.6f, cz), Quaternion.identity, new Vector3(0.03f, 1.0f, 1.3f), nn => 0, new[] { Mat("Soot", new Color(0.06f, 0.05f, 0.05f), Look.Toon) }, false, 0, false);
        BoxPiece("Embers", new Vector3(fx + 0.7f, F0 + 0.12f, cz), Quaternion.identity, new Vector3(0.3f, 0.1f, 0.9f), nn => 0, new[] { Mat("Embers", new Color(1f, 0.45f, 0.1f), Look.Glow) }, false, 0, false);
        BoxPiece("Mantel", new Vector3(fx + 0.55f, F0 + 2.05f, cz), Quaternion.identity, new Vector3(1.1f, 0.12f, 2.9f), nn => 0, new[] { woodDark }, false, 0, false);
        BoxPiece("ChimneyBreast", new Vector3(fx + 0.3f, (F0 + 2.1f + F1) / 2f, cz), Quaternion.identity, new Vector3(0.6f, F1 - F0 - 2.1f, 1.8f), nn => 0, new[] { stone }, false, 0);
        blocked.Add(new Bounds(new Vector3(fx + 1.0f, F0 + 1.5f, cz), new Vector3(3.0f, 3f, 3.2f)));
        var glow = new GameObject("FireGlow");
        glow.transform.SetParent(wing, false);
        glow.transform.position = new Vector3(fx + 1.2f, F0 + 0.8f, cz);
        var l = glow.AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(1f, 0.55f, 0.25f); l.range = 6f; l.intensity = 1.6f; l.shadows = LightShadows.None;
        var red = Mat("Red", Red, Look.Toon);
        var white = Mat("Snow", SnowWhite, Look.Toon);
        var pine = Mat("Pine", Pine, Look.Toon);
        for (int i = 0; i < 4; i++)
        {
            float z = cz - 1.05f + i * 0.7f;
            var m = i % 2 == 1 ? pine : red;
            BoxPiece("Stocking", new Vector3(fx + 1.13f, F0 + 1.68f, z), Quaternion.identity, new Vector3(0.07f, 0.55f, 0.2f), nn => 0, new[] { m }, false, 0, false);
            BoxPiece("StockingToe", new Vector3(fx + 1.13f, F0 + 1.45f, z + 0.1f), Quaternion.identity, new Vector3(0.07f, 0.13f, 0.28f), nn => 0, new[] { m }, false, 0, false);
            BoxPiece("StockingCuff", new Vector3(fx + 1.14f, F0 + 1.93f, z), Quaternion.identity, new Vector3(0.08f, 0.1f, 0.23f), nn => 0, new[] { white }, false, 0, false);
        }
        var ring = SaveMesh(MeshKit.Torus(0.45f, 0.13f, 24, 10), "Holiday_Annex_MantelWreath");
        var wr = MeshObject("MantelWreath", wing, ring, Mat("Wreath", WreathGreen, Look.Toon), false);
        wr.transform.position = new Vector3(fx + 0.62f, F0 + 3.2f, cz);
        wr.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
        BoxPiece("MantelBow", new Vector3(fx + 0.66f, F0 + 2.75f, cz), Quaternion.identity, new Vector3(0.08f, 0.14f, 0.36f), nn => 0, new[] { red }, false, 0, false);
    }

    static void BuildPorchAndBalcony()
    {
        // front porch at floor level around the front door, steps down to the east
        float pz0 = AZ0 - 2.6f, px0 = 63.3f, px1 = 73.3f, pzc = (pz0 + AZ0) / 2f;
        BoxPiece("Ground_Porch", new Vector3((px0 + px1) / 2f, F0 - 0.1f, pzc), Quaternion.identity, new Vector3(px1 - px0, 0.2f, AZ0 - pz0), nn => nn.y > 0.5f ? 0 : 1, new[] { wood, woodDark }, true, terrainLayer);
        BoxPiece("PorchSkirt", new Vector3((px0 + px1) / 2f, (0.6f + F0 - 0.2f) / 2f, pz0 + 0.1f), Quaternion.identity, new Vector3(px1 - px0, F0 - 0.2f - 0.6f, 0.15f), nn => 0, new[] { stone }, false, 0);
        BoxPiece("PorchSkirtW", new Vector3(px0 + 0.075f, (0.6f + F0 - 0.2f) / 2f, pzc), Quaternion.identity, new Vector3(0.15f, F0 - 0.2f - 0.6f, AZ0 - pz0), nn => 0, new[] { stone }, false, 0);
        float groundY = GroundY(78.5f, pzc, 1.1f);
        int steps = Mathf.Max(3, Mathf.RoundToInt((F0 - groundY) / 0.22f));
        float rise = (F0 - groundY) / steps, run = 0.32f;
        var parts = new List<KeyValuePair<Mesh, Matrix4x4>>();
        for (int i = 0; i < steps; i++)
        {
            float top = F0 - rise * i, x = px1 + run * (i + 0.5f), h = top - (groundY - 0.3f);
            parts.Add(new KeyValuePair<Mesh, Matrix4x4>(MeshKit.Box(new Vector3(run + 0.01f, h, 2.4f)), Matrix4x4.Translate(new Vector3(x, top - h / 2f, pzc))));
        }
        MeshObject("PorchSteps", wing, SaveMesh(MeshKit.Combine("PorchSteps", parts), "Holiday_Annex_PorchSteps"), wood);
        Ramp("PorchStepRamp", new Vector3(px1 + run * steps, groundY, pzc), new Vector3(px1, F0, pzc), 2.4f);
        BuildRail("PorchRailS", new Vector3(px0, F0, pz0 + 0.05f), new Vector3(px1, F0, pz0 + 0.05f), trimWhite, true);
        BuildRail("PorchRailW", new Vector3(px0, F0, pz0 + 0.05f), new Vector3(px0, F0, AZ0), trimWhite, true);

        // long balcony on the second floor across the south front (it roofs the porch)
        float bx0 = 58.7f, bx1 = 78.9f;
        BoxPiece("Ground_Balcony", new Vector3((bx0 + bx1) / 2f, F1 - 0.1f, pzc), Quaternion.identity, new Vector3(bx1 - bx0, 0.2f, AZ0 - pz0), nn => nn.y > 0.5f ? 0 : 1, new[] { wood, woodDark }, true, terrainLayer);
        foreach (float x in new[] { bx0 + 0.15f, px0 + 0.1f, 68.3f - 1.6f, 68.3f + 1.6f, px1 - 0.1f, bx1 - 0.15f })
        {
            float baseY = x >= px0 && x <= px1 ? F0 : GroundY(x, pz0 + 0.2f, 1.2f);
            BoxPiece("BalconyPost", new Vector3(x, (baseY + F1 - 0.2f) / 2f, pz0 + 0.15f), Quaternion.identity, new Vector3(0.26f, F1 - 0.2f - baseY, 0.26f), nn => 0, new[] { trimWhite }, false, 0);
        }
        BuildRail("BalconyRailS", new Vector3(bx0, F1, pz0 + 0.05f), new Vector3(bx1, F1, pz0 + 0.05f), trimWhite, true);
        BuildRail("BalconyRailW", new Vector3(bx0, F1, AZ0), new Vector3(bx0, F1, pz0 + 0.05f), trimWhite, true);
        BuildRail("BalconyRailE", new Vector3(bx1, F1, AZ0), new Vector3(bx1, F1, pz0 + 0.05f), trimWhite, true);
        foreach (var lp in new[] { new Vector3(66.0f, F0 + 3.6f, AZ0 - 0.6f), new Vector3(70.6f, F0 + 3.6f, AZ0 - 0.6f), new Vector3(62.0f, F1 + 3.2f, AZ0 - 0.6f), new Vector3(75.0f, F1 + 3.2f, AZ0 - 0.6f) })
        {
            var lantern = new GameObject("PorchLantern");
            lantern.transform.SetParent(wing, false);
            lantern.transform.position = lp;
            var ll = lantern.AddComponent<Light>();
            ll.type = LightType.Point; ll.color = new Color(1f, 0.7f, 0.4f); ll.range = 6f; ll.intensity = 1.2f; ll.shadows = LightShadows.None;
        }
        float sy = GroundY(68.3f, AZ1 + 1.0f, 4.0f);
        BoxPiece("BackStoop", new Vector3(68.3f, (sy - 0.3f + F0) / 2f, AZ1 + 0.75f), Quaternion.identity, new Vector3(2.8f, Mathf.Max(0.3f, F0 - sy + 0.3f), 1.5f), nn => nn.y > 0.5f ? 0 : 1, new[] { wood, stone }, true, terrainLayer);
        Log("Porch: " + (px1 - px0).ToString("0") + " m deck with " + steps + " steps east down to y " + groundY.ToString("0.0") + "; balcony " + (bx1 - bx0).ToString("0") + " m across the front; back stoop at y " + sy.ToString("0.0"));
    }

    // ------------------------------------------------------------------ furniture

    static void Furnish(Scene scene)
    {
        float iW = AX0 + WALL, iE = AX1 - WALL, iS = AZ0 + WALL, iN = AZ1 - WALL, pf = PART / 2f;
        System.Func<string[], Transform> scenePick = names => FindSrc(scene, names);
        var sofa = Prefab("Couch_12") ?? scenePick(new[] { "Zoe_Group/Couch_2" });
        var sofa2 = Prefab("Couch_15") ?? scenePick(new[] { "Group_Couch/Couch (3)" });
        var coffee = Prefab("Coffee Table_3") ?? scenePick(new[] { "Zoe_Group/Coffee Table_2" });
        var bigTable = scenePick(new[] { "Large Table" }) ?? scenePick(new[] { "Large Table (1)" });
        var bench = Prefab("Kitchen Bench");
        var island = Prefab("Kitchen Island_3") ?? scenePick(new[] { "Zoe_Group/Kitchen/Kitchen Island" });
        var cab1 = scenePick(new[] { "Zoe_Group/Kitchen/Kitchen Cabinet_1" });
        var cab2 = scenePick(new[] { "Zoe_Group/Kitchen/Kitchen Cabinet_2" });
        var fridge = scenePick(new[] { "Refrigerator" });
        var plant = Prefab("Medium Plant_1");
        var smallPlant = Prefab("Small Plant_1");
        var piano = Prefab("Piano_1");
        var tvCab = Prefab("TV Cabinet") ?? scenePick(new[] { "Zoe_Group/TV Cabinet" });
        var tv = Prefab("TV_2") ?? scenePick(new[] { "TV" });
        var shelf = Prefab("Bookshelf_4") ?? scenePick(new[] { "Group_Bookshelf/Bookshelf (3)" });
        var shelf2 = Prefab("Bookshelf_2") ?? shelf;
        var bed = scenePick(new[] { "StaticDestructibles/Bed (2)" });
        var bed2 = scenePick(new[] { "Bed_2", "Bed_3" }) ?? bed;
        var wardrobe = Prefab("Wardrobe_2") ?? scenePick(new[] { "Wardrobe" });
        var dresser = Prefab("Dresser_2") ?? scenePick(new[] { "Group_Dresser/Dresser (1)" });
        var night = scenePick(new[] { "Zoe_Group/Group_Room/Nightstand_2" });
        var desk = scenePick(new[] { "Desk_2", "StaticDestructibles/Desk (2)" });
        var chair = scenePick(new[] { "PhysicsProps/Chair_02 (6)", "PhysicsProps/Chair_02" });
        var armchair = scenePick(new[] { "Zoe_Group/Chair_5", "Zoe_Group/Chair" });
        int placed = 0, wanted = 0;
        System.Func<GameObject, GameObject> n = gobj => { wanted++; if (gobj != null) placed++; return gobj; };
        var red = new Color(0.75f, 0.1f, 0.12f); var green = new Color(0.15f, 0.45f, 0.25f); var gold = new Color(0.95f, 0.85f, 0.3f);
        var blue = new Color(0.2f, 0.35f, 0.7f); var cream = new Color(0.95f, 0.9f, 0.8f); var white = new Color(0.95f, 0.95f, 0.95f);

        // ---------- ground: living room
        var treePos = new Vector3(59.3f, F0 + 0.01f, 9.6f);
        BuildTree(wing, treePos, 3.6f, Quaternion.LookRotation(new Vector3(1f, 0f, -1f)));
        blocked.Add(new Bounds(treePos + Vector3.up * 1.8f, new Vector3(2.8f, 3.6f, 2.8f)));
        Present(treePos + new Vector3(1.3f, 0f, -0.6f), new Vector3(0.6f, 0.45f, 0.6f), red, gold, 15f);
        Present(treePos + new Vector3(0.6f, 0f, -1.3f), new Vector3(0.5f, 0.55f, 0.5f), blue, white, -20f);
        Present(treePos + new Vector3(1.5f, 0f, 0.4f), new Vector3(0.7f, 0.35f, 0.45f), green, red, 40f);
        Rug(new Vector3(62.2f, F0, 5.0f), new Vector2(4.6f, 3.6f), new Color(0.55f, 0.08f, 0.1f));
        var s = n(Furniture(sofa, "Sofa", Vector3.left, CX0, 5.0f, F0, Fit2.TallBack, 0.6f));
        if (s != null) s.name = "Sofa (House Living)";
        n(Furniture(coffee, "Coffee table", Vector3.left, CX0, 5.0f, F0, Fit2.Keep, 3.4f));
        n(Furniture(plant, "Living plant", Vector3.forward, iS, 58.6f, F0, Fit2.Keep));
        n(Furniture(armchair, "Armchair", Vector3.back, 11.0f - pf, 65.3f, F0, Fit2.TallBack, 0.3f));
        // ---------- ground: kitchen + dining
        n(Furniture(fridge, "Fridge", Vector3.back, iN, 63.0f, F0, Fit2.TallBack));
        n(Furniture(cab1, "Cabinet 1", Vector3.left, CX0 - pf, 13.4f, F0, Fit2.LongAlong));
        n(Furniture(cab2, "Cabinet 2", Vector3.back, iN, 65.3f, F0, Fit2.LongAlong));
        n(Furniture(island, "Island", Vector3.back, iN, 64.1f, F0, Fit2.LongAlong, 2.6f));
        n(Furniture(bigTable, "Dining table", Vector3.forward, 11.0f + pf, 60.0f, F0, Fit2.LongAlong, 1.6f));
        n(Furniture(bench, "Dining bench", Vector3.forward, 11.0f + pf, 60.0f, F0, Fit2.LongAlong, 0.3f));
        Crate(new Vector3(61.4f, F0, 19.0f), 0.9f, 10f);
        Crate(new Vector3(61.4f, F0 + 0.9f, 19.0f), 0.6f, 35f);
        // ---------- ground: entry, office, games room, laundry
        n(Furniture(smallPlant, "Entry plant", Vector3.forward, iS, CX1 - 0.6f, F0, Fit2.Keep));
        n(Furniture(desk, "Office desk", Vector3.right, CX1 + pf, 4.2f, F0, Fit2.LongAlong));
        n(Furniture(chair, "Office chair", Vector3.right, CX1 + pf, 4.2f, F0, Fit2.Keep, 1.5f));
        n(Furniture(shelf, "Office bookshelf", Vector3.back, SP1 - pf, 78.0f, F0, Fit2.LongAlong));
        n(Furniture(piano, "Piano", Vector3.back, 14.5f - pf, 73.4f, F0, Fit2.TallBack));
        n(Furniture(sofa2, "Games sofa", Vector3.forward, SP1 + pf, 77.8f, F0, Fit2.TallBack));
        n(Furniture(tvCab, "TV cabinet", Vector3.back, 14.5f - pf, 77.6f, F0, Fit2.LongAlong));
        Rug(new Vector3(76.0f, F0, 11.9f), new Vector2(4.0f, 2.6f), new Color(0.15f, 0.35f, 0.25f));
        Appliance(new Vector3(74.0f, F0, iN - 0.7f), "Washer", new Color(0.25f, 0.3f, 0.35f));
        Appliance(new Vector3(75.5f, F0, iN - 0.7f), "Dryer", new Color(0.25f, 0.3f, 0.35f));
        Crate(new Vector3(78.5f, F0, 15.4f), 0.9f, 0f);

        // ---------- second floor
        n(Furniture(bed2, "Bed 2", Vector3.left, CX0 - pf, 4.5f, F1, Fit2.TallBack));
        n(Furniture(dresser, "Bed 2 dresser", Vector3.right, iW, 4.2f, F1, Fit2.LongAlong));
        Toilet(new Vector3(CX0 + pf, F1, 3.1f), Vector3.right);
        Vanity(new Vector3(CX0 + pf, F1, 5.2f), Vector3.right);
        Bathtub(new Vector3(CX1 - 0.9f, F1, 3.9f), false);
        n(Furniture(bed2, "Kids bed", Vector3.left, iE, 4.5f, F1, Fit2.TallBack));
        Crate(new Vector3(71.3f, F1, 3.0f), 0.9f, 15f);
        Present(new Vector3(72.0f, F1, 4.6f), new Vector3(0.6f, 0.5f, 0.6f), red, white, 10f);
        n(Furniture(bed, "Master bed", Vector3.left, CX0 - pf, 12.8f, F1, Fit2.TallBack));
        n(Furniture(night, "Master nightstand", Vector3.left, CX0 - pf, 10.3f, F1, Fit2.Keep));
        n(Furniture(wardrobe, "Master wardrobe", Vector3.back, 15.8f - pf, 58.6f, F1, Fit2.TallBack));
        Toilet(new Vector3(iW, F1, 16.7f), Vector3.right);
        Vanity(new Vector3(61.7f - pf, F1, 18.9f), Vector3.left);
        ClothesRail(new Vector3(CX0 + 0.3f, F1, iN), new Vector3(CX1 - 0.3f, F1, iN), Vector3.back);
        ClothesRail(new Vector3(CX1 - pf, F1, CZN + 0.4f), new Vector3(CX1 - pf, F1, iN - 0.9f), Vector3.left);
        n(Furniture(bigTable, "Craft table", Vector3.back, iN, 75.0f, F1, Fit2.LongAlong, 3.2f));
        n(Furniture(shelf2, "Craft bookshelf", Vector3.left, iE, 17.5f, F1, Fit2.LongAlong));
        Crate(new Vector3(71.4f, F1, 18.9f), 1.0f, 5f);
        Crate(new Vector3(72.6f, F1, 19.0f), 0.8f, 25f);
        Present(new Vector3(77.5f, F1, 10.4f), new Vector3(0.7f, 0.5f, 0.6f), green, gold, 25f);
        Present(new Vector3(78.4f, F1, 11.1f), new Vector3(0.45f, 0.7f, 0.45f), cream, red, -10f);

        // ---------- third floor
        n(Furniture(desk, "Wrapping desk", Vector3.left, CX0 - pf, 3.6f, F2, Fit2.LongAlong));
        n(Furniture(chair, "Wrapping chair", Vector3.left, CX0 - pf, 3.6f, F2, Fit2.Keep, 1.5f));
        Present(new Vector3(61.5f, F2, 3.0f), new Vector3(0.7f, 0.5f, 0.6f), red, gold, 12f);
        Present(new Vector3(61.5f, F2 + 0.5f, 3.0f), new Vector3(0.45f, 0.35f, 0.45f), green, white, 40f);
        Present(new Vector3(61.4f, F2, 4.4f), new Vector3(0.5f, 0.6f, 0.5f), blue, red, -20f);
        Present(new Vector3(62.4f, F2, 5.6f), new Vector3(0.9f, 0.3f, 0.5f), cream, red, 70f);
        Toilet(new Vector3(CX0 + pf, F2, 3.1f), Vector3.right);
        Vanity(new Vector3(CX0 + pf, F2, 5.2f), Vector3.right);
        Bathtub(new Vector3(CX1 - 0.9f, F2, 3.9f), false);
        n(Furniture(desk, "Study desk", Vector3.right, CX1 + pf, 3.8f, F2, Fit2.LongAlong));
        n(Furniture(chair, "Study chair", Vector3.right, CX1 + pf, 3.8f, F2, Fit2.Keep, 1.5f));
        n(Furniture(bed2, "Guest bed", Vector3.back, iN, 62.2f, F2, Fit2.TallBack));
        n(Furniture(wardrobe, "Guest wardrobe", Vector3.forward, SP1 + pf, 64.2f, F2, Fit2.TallBack));
        n(Furniture(plant, "Guest plant", Vector3.left, CX0 - pf, 15.0f, F2, Fit2.Keep));
        Crate(new Vector3(69.6f, F2, 19.0f), 1.0f, 0f);
        Crate(new Vector3(69.6f, F2 + 1.0f, 19.0f), 0.7f, 20f);
        Crate(new Vector3(68.4f, F2, 19.1f), 0.8f, 10f);
        Crate(new Vector3(71.4f, F2, 14.4f), 1.0f, 0f);
        Crate(new Vector3(71.4f, F2, 15.6f), 0.8f, 30f);
        Crate(new Vector3(72.8f, F2, 19.0f), 0.9f, 15f);
        n(Furniture(sofa2, "Attic sofa", Vector3.forward, SP1 + pf, 76.5f, F2, Fit2.TallBack));
        Present(new Vector3(74.0f, F2, 15.0f), new Vector3(0.8f, 0.6f, 0.8f), red, green, 30f);
        Present(new Vector3(75.1f, F2, 15.4f), new Vector3(0.5f, 0.4f, 0.5f), gold, red, -15f);
        Log("House furniture: " + placed + " of " + wanted + " pieces placed.");
    }

    static void AddFireStarters(Mission mission)
    {
        int i = 0;
        foreach (var p in StarterSpots)
        {
            var go = new GameObject("FireStarter (House " + (++i) + ")");
            go.transform.SetParent(mission.transform, false);
            go.transform.position = p;
            mission.fireStarters.Add(go.AddComponent<FireStarter>());
            float nearest = ClientSpots.Min(c => Vector3.Distance(c, p));
            if (nearest < 12f) Warn("Fire starter " + i + " is only " + nearest.ToString("0.0") + " m from a client.");
        }
        EditorUtility.SetDirty(mission);
        Log("Fire starters: +2 in the house (games room, attic playroom), each at least " +
            StarterSpots.Min(p => ClientSpots.Min(c => Vector3.Distance(c, p))).ToString("0") + " m from every client.");
    }

    static float GroundY(float x, float z, float fallback)
    {
        RaycastHit h;
        return Physics.Raycast(new Vector3(x, 30f, z), Vector3.down, out h, 40f, ~0, QueryTriggerInteraction.Ignore) && !h.transform.IsChildOf(wing) ? h.point.y : fallback;
    }

    static float BridgeFloorAt(float x) { return x <= BXL ? BFLOOR : Mathf.Lerp(BFLOOR, F1, (x - BXL) / (BX1 - BXL)); }

    // Enclosed bridge from the house's back window (sill y 11.0) down a short flight into the
    // cottage's upper corridor (y 9.0): flat landing at the window, steps, sloped ceiling and roof.
    static void BuildBridge()
    {
        float zc = (BZ0 + BZ1) / 2f, zw = BZ1 - BZ0;
        Material inside = wood;
        Slab("Bridge Landing", new Vector3(BX0, BFLOOR - 0.2f, BZ0), new Vector3(BXL + 0.05f, BFLOOR, BZ1), carpet, woodDark);
        SlopedBox("Bridge Underside", new Vector3(BXL, BFLOOR - 0.3f, zc), new Vector3(BX1, F1 - 0.3f, zc), zw, 0.2f, nn => nn.y < -0.3f ? 1 : 0, new[] { inside, woodDark }, true);
        int steps = 10;
        float run = (BX1 - BXL) / steps, rise = (BFLOOR - F1) / steps;
        var parts = new List<KeyValuePair<Mesh, Matrix4x4>>();
        var runner = new List<KeyValuePair<Mesh, Matrix4x4>>();
        for (int i = 0; i < steps; i++)
        {
            float top = BFLOOR - rise * (i + 1);
            float x = BXL + run * (i + 0.5f);
            float under = BridgeFloorAt(x) - 0.45f;
            float h = top - under;
            parts.Add(new KeyValuePair<Mesh, Matrix4x4>(MeshKit.Box(new Vector3(run + 0.01f, h, zw - 2f * WALL)), Matrix4x4.Translate(new Vector3(x, top - h / 2f, zc))));
            runner.Add(new KeyValuePair<Mesh, Matrix4x4>(MeshKit.Box(new Vector3(run + 0.01f, 0.012f, 1.3f)), Matrix4x4.Translate(new Vector3(x, top + 0.006f, zc))));
        }
        MeshObject("BridgeSteps", wing, SaveMesh(MeshKit.Combine("BridgeSteps", parts), "Holiday_Annex_BridgeSteps"), wood);
        MeshObject("BridgeRunner", wing, SaveMesh(MeshKit.Combine("BridgeRunner", runner), "Holiday_Annex_BridgeRunner"), carpet, false);
        Ramp("BridgeStairCollision", new Vector3(BXL, BFLOOR, zc), new Vector3(BX1, F1, zc), zw - 2f * WALL);

        float wallTop = BHEIGHT + 0.2f;
        foreach (float side in new[] { -1f, 1f })
        {
            float z0 = side < 0 ? BZ0 : BZ1 - WALL, z1 = z0 + WALL;
            Vector3 inward = side < 0 ? Vector3.forward : Vector3.back;
            var flat = MeshKit.PrismTriangles(new[] { new Vector2(BX0, BFLOOR - 0.2f), new Vector2(BXL + 0.02f, BFLOOR - 0.2f), new Vector2(BXL + 0.02f, BFLOOR + wallTop), new Vector2(BX0, BFLOOR + wallTop) }, z0, z1);
            Solid("Bridge Wall", flat, nn => Vector3.Dot(nn, inward) > 0.5f ? 0 : 1, new[] { inside, siding }, true);
            var sl = MeshKit.PrismTriangles(new[] { new Vector2(BXL, BFLOOR - 0.4f), new Vector2(BX1, F1 - 0.4f), new Vector2(BX1, F1 + wallTop), new Vector2(BXL, BFLOOR + wallTop) }, z0, z1);
            Solid("Bridge Wall", sl, nn => Vector3.Dot(nn, inward) > 0.5f ? 0 : 1, new[] { inside, siding }, true);
            float fz = side < 0 ? BZ0 - 0.02f : BZ1 + 0.02f;
            foreach (float fx in new[] { 51.8f, 54.0f, 56.2f })
            {
                float fy = BridgeFloorAt(fx) + 1.9f;
                BoxPiece("BridgeWindowGlass", new Vector3(fx, fy, fz), Quaternion.identity, new Vector3(0.9f, 1.2f, 0.02f), nn => 0, new[] { Mat("NightGlass", new Color(0.18f, 0.26f, 0.38f), Look.Toon) }, false, 0, false);
                BoxPiece("BridgeWindowFrame", new Vector3(fx, fy + 0.65f, fz), Quaternion.identity, new Vector3(1.1f, 0.1f, 0.05f), nn => 0, new[] { trimWhite }, false, 0, false);
                BoxPiece("BridgeWindowFrame", new Vector3(fx, fy - 0.65f, fz), Quaternion.identity, new Vector3(1.1f, 0.1f, 0.05f), nn => 0, new[] { trimWhite }, false, 0, false);
                BoxPiece("BridgeWindowFrame", new Vector3(fx - 0.5f, fy, fz), Quaternion.identity, new Vector3(0.1f, 1.3f, 0.05f), nn => 0, new[] { trimWhite }, false, 0, false);
                BoxPiece("BridgeWindowFrame", new Vector3(fx + 0.5f, fy, fz), Quaternion.identity, new Vector3(0.1f, 1.3f, 0.05f), nn => 0, new[] { trimWhite }, false, 0, false);
                BoxPiece("BridgeWindowFrame", new Vector3(fx, fy, fz), Quaternion.identity, new Vector3(0.05f, 1.2f, 0.04f), nn => 0, new[] { trimWhite }, false, 0, false);
            }
        }
        Slab("Bridge Ceiling Flat", new Vector3(BX0, BFLOOR + BHEIGHT, BZ0), new Vector3(BXL + 0.05f, BFLOOR + BHEIGHT + 0.2f, BZ1), inside, inside);
        SlopedBox("Bridge Ceiling", new Vector3(BXL, BFLOOR + BHEIGHT + 0.1f, zc), new Vector3(BX1, F1 + BHEIGHT + 0.1f, zc), zw, 0.2f, nn => nn.y < -0.3f ? 0 : 1, new[] { inside, woodDark }, true);
        float roofY = BHEIGHT + 0.35f;
        BoxPiece("Bridge Roof Flat", new Vector3((BX0 + BXL) / 2f, BFLOOR + roofY, zc), Quaternion.identity, new Vector3(BXL - BX0 + 0.1f, 0.2f, zw + 0.6f), nn => nn.y > 0.3f ? 0 : 1, new[] { roofMat, woodDark }, false, 0);
        SlopedBox("Bridge Roof", new Vector3(BXL, BFLOOR + roofY, zc), new Vector3(BX1 - 0.1f, F1 + roofY, zc), zw + 0.6f, 0.2f, nn => nn.y > 0.3f ? 0 : 1, new[] { roofMat, woodDark }, false);
        foreach (float s in new[] { -1f, 1f })
        {
            Vector3 off = new Vector3(0f, -0.15f, s * (zw / 2f + 0.3f));
            Vector3 a = new Vector3(BX0, BFLOOR + roofY, zc) + off, m = new Vector3(BXL, BFLOOR + roofY, zc) + off, b = new Vector3(BX1 - 0.1f, F1 + roofY, zc) + off;
            BoxPiece("Bridge Gutter", (a + m) / 2f, Quaternion.identity, new Vector3(m.x - a.x, 0.08f, 0.08f), nn => 0, new[] { woodDark }, false, 0, false);
            BoxPiece("Bridge Gutter", (m + b) / 2f, Quaternion.LookRotation((b - m).normalized, Vector3.up), new Vector3(0.08f, 0.08f, (b - m).magnitude), nn => 0, new[] { woodDark }, false, 0, false);
        }
        foreach (float px in new[] { 54.3f, 56.7f })
            foreach (float pz in new[] { BZ0 + 0.15f, BZ1 - 0.15f })
            {
                float topY = BridgeFloorAt(px) - 0.55f;
                float gy = GroundY(px, pz, 2f);
                BoxPiece("BridgePost", new Vector3(px, (gy + topY) / 2f, pz), Quaternion.identity, new Vector3(0.26f, topY - gy, 0.26f), nn => 0, new[] { woodDark }, false, 0);
            }
        Log("Bridge: x " + BX0 + " -> " + BX1 + ", landing at y " + BFLOOR + " (the house window sill), " + steps + " steps down to the house's second floor at y " + F1);
    }

    // A box of the given width (z) and thickness laid along the slope from a to b (both at zc).
    static void SlopedBox(string name, Vector3 a, Vector3 b, float width, float thick, System.Func<Vector3, int> sub, Material[] mats, bool terrain)
    {
        Vector3 d = b - a;
        Vector3 up = Vector3.Cross(Vector3.forward, d.normalized);
        if (up.y < 0f) up = -up;
        BoxPiece(name, (a + b) / 2f, Quaternion.LookRotation(Vector3.forward, up), new Vector3(d.magnitude + 0.1f, thick, width), sub, mats, terrain, terrain ? terrainLayer : 0);
    }

    static bool IsBatched(Transform t)
    {
        return t.GetComponentsInChildren<MeshFilter>().Any(mf => mf.sharedMesh != null && mf.sharedMesh.name.StartsWith("Combined Mesh"));
    }

    // A scene object to copy, by path suffix; statically batched ones (sharing one merged mesh, so
    // their size and placement come out wrong) are skipped.
    static Transform FindSrc(Scene scene, params string[] suffixes)
    {
        foreach (var s in suffixes)
        {
            var t = AllInScene<Transform>(scene).FirstOrDefault(x => x.gameObject.activeInHierarchy && !IsBakeOriginal(x) && PathOf(x).EndsWith(s) && !IsBatched(x));
            if (t != null) return t;
        }
        return null;
    }

    // Toilet (visual + collider) against a wall: tank at the wall, bowl and seat toward the room.
    static void Toilet(Vector3 wallPoint, Vector3 inward)
    {
        var rot = Quaternion.LookRotation(inward, Vector3.up);
        Vector3 f = wallPoint;
        BoxPiece("Toilet Tank", f + rot * new Vector3(0f, 1.15f, 0.25f), rot, new Vector3(1.0f, 0.75f, 0.4f), nn => 0, new[] { porcelain }, false, 0);
        BoxPiece("Toilet Lid", f + rot * new Vector3(0f, 1.55f, 0.25f), rot, new Vector3(1.05f, 0.06f, 0.45f), nn => 0, new[] { porcelain }, false, 0, false);
        var bowl = MeshObject("Toilet Bowl", wing, SaveMesh(MeshKit.Frustum(0.36f, 0.48f, 0.75f, 16), "Holiday_Annex_ToiletBowl_" + (++pieceId)), porcelain);
        bowl.transform.position = f + rot * new Vector3(0f, 0f, 0.85f);
        bowl.transform.localScale = new Vector3(1f, 1f, 1.25f);
        bowl.transform.rotation = rot;
        BoxPiece("Toilet Seat", f + rot * new Vector3(0f, 0.78f, 0.9f), rot, new Vector3(0.95f, 0.06f, 1.15f), nn => 0, new[] { Mat("SeatWhite", new Color(0.97f, 0.97f, 0.96f), Look.Toon) }, false, 0, false);
        var col = new GameObject("Toilet Collider"); col.transform.SetParent(wing, false);
        col.transform.position = f + rot * new Vector3(0f, 0.6f, 0.65f); col.transform.rotation = rot;
        col.AddComponent<BoxCollider>().size = new Vector3(1.0f, 1.2f, 1.3f);
        blocked.Add(new Bounds(f + inward * 0.7f + Vector3.up * 0.8f, new Vector3(1.6f, 1.6f, 1.6f)));
    }

    // Vanity: cabinet with a basin, tap and a mirror above, against a wall.
    static void Vanity(Vector3 wallPoint, Vector3 inward)
    {
        var rot = Quaternion.LookRotation(inward, Vector3.up);
        Vector3 f = wallPoint;
        BoxPiece("Vanity", f + rot * new Vector3(0f, 0.55f, 0.4f), rot, new Vector3(1.6f, 1.1f, 0.8f), nn => 0, new[] { woodDark }, false, 0);
        BoxPiece("Vanity Top", f + rot * new Vector3(0f, 1.13f, 0.42f), rot, new Vector3(1.7f, 0.06f, 0.86f), nn => 0, new[] { porcelain }, false, 0, false);
        BoxPiece("Basin", f + rot * new Vector3(0f, 1.15f, 0.45f), rot, new Vector3(0.8f, 0.03f, 0.5f), nn => 0, new[] { Mat("BathWater", new Color(0.55f, 0.75f, 0.85f), Look.Toon) }, false, 0, false);
        var chrome = Mat("Chrome", new Color(0.78f, 0.8f, 0.83f), Look.Toon);
        BoxPiece("Tap", f + rot * new Vector3(0f, 1.3f, 0.12f), rot, new Vector3(0.08f, 0.3f, 0.08f), nn => 0, new[] { chrome }, false, 0, false);
        BoxPiece("Mirror", f + rot * new Vector3(0f, 2.3f, 0.03f), rot, new Vector3(1.4f, 1.3f, 0.04f), nn => 0, new[] { Mat("Mirror", new Color(0.72f, 0.82f, 0.88f), Look.Shiny) }, false, 0, false);
        BoxPiece("Mirror Frame", f + rot * new Vector3(0f, 2.3f, 0.02f), rot, new Vector3(1.55f, 1.45f, 0.03f), nn => 0, new[] { chrome }, false, 0, false);
        blocked.Add(new Bounds(f + inward * 0.4f + Vector3.up * 0.6f, new Vector3(1.8f, 1.2f, 1.8f)));
    }

    // Average height of the mesh near the given side, used to find an object's tall "back"
    // (sofa back, bed headboard, toilet tank).
    static float SideHeight(GameObject go, Vector3 dir, Bounds b)
    {
        float sum = 0f; int n = 0;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<Renderer>();
            if (mf.sharedMesh == null || mr == null || !mr.enabled) continue;
            Vector3[] verts;
            try { verts = mf.sharedMesh.vertices; } catch { continue; }
            var m = mf.transform.localToWorldMatrix;
            int stride = Mathf.Max(1, verts.Length / 600);
            for (int i = 0; i < verts.Length; i += stride)
            {
                Vector3 p = m.MultiplyPoint3x4(verts[i]);
                float t = Vector3.Dot(p - b.center, dir) / Mathf.Max(0.01f, Mathf.Abs(Vector3.Dot(b.extents, dir)));
                if (t > 0.45f) { sum += p.y - b.min.y; n++; }
            }
        }
        return n > 0 ? sum / n : 0f;
    }

    enum Fit2 { TallBack, LongAlong, Keep }

    // Copies a piece of furniture, turns it to face the room (tall side or long side to the wall),
    // and stands it against the wall whose inside face is at wallCoord, centred at `along`. If it
    // would cut into a cottage wall, a doorway, a window, a client, cash or another piece, it is
    // tried again at 85% and 70% size, and otherwise left out.
    static GameObject Furniture(Transform src, string label, Vector3 wallInward, float wallCoord, float along, float floorY, Fit2 fit, float gap = 0.05f, float scale = 1f)
    {
        if (src == null) { Warn("Furniture to copy is missing for " + label); return null; }
        string why = "";
        foreach (float s in new[] { 1f, 0.85f, 0.7f })
        {
            var copy = Object.Instantiate(src.gameObject, wing);
            copy.name = src.name + " (Cottage " + label + ")";
            copy.transform.position = src.position;
            copy.transform.rotation = src.rotation;
            copy.transform.localScale = src.lossyScale * (s * scale);
            Vector3 toWall = -wallInward;
            if (fit != Fit2.Keep)
            {
                float bestScore = float.MinValue, bestYaw = 0f;
                foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
                {
                    copy.transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * src.rotation;
                    Bounds b = RenderBounds(copy);
                    float alongSize = Mathf.Abs(toWall.x) > 0.5f ? b.size.z : b.size.x;
                    float depthSize = Mathf.Abs(toWall.x) > 0.5f ? b.size.x : b.size.z;
                    float score = SideHeight(copy, toWall, b) - SideHeight(copy, -toWall, b);
                    if (fit == Fit2.LongAlong) score += alongSize >= depthSize ? 10f : 0f;
                    if (score > bestScore) { bestScore = score; bestYaw = yaw; }
                }
                copy.transform.rotation = Quaternion.AngleAxis(bestYaw, Vector3.up) * src.rotation;
            }
            Bounds f = RenderBounds(copy);
            Vector3 target = Mathf.Abs(wallInward.x) > 0.5f
                ? new Vector3(wallCoord + wallInward.x * (f.extents.x + gap), floorY + f.extents.y + 0.01f, along)
                : new Vector3(along, floorY + f.extents.y + 0.01f, wallCoord + wallInward.z * (f.extents.z + gap));
            copy.transform.position += target - f.center;
            Physics.SyncTransforms();
            Bounds fb = RenderBounds(copy);
            var shrunk = new Bounds(fb.center, fb.size - Vector3.one * 0.12f);
            var wallHit = Physics.OverlapBox(shrunk.center, shrunk.extents, Quaternion.identity, 1 << terrainLayer, QueryTriggerInteraction.Ignore)
                .FirstOrDefault(c => c.transform.IsChildOf(wing) && !c.transform.IsChildOf(copy.transform));
            int blockIdx = blocked.FindIndex(bb => bb.Intersects(shrunk));
            if (wallHit == null && blockIdx < 0)
            {
                blocked.Add(fb);
                if (s < 1f) Log("  " + label + " (" + src.name + ") shrunk to " + Mathf.RoundToInt(s * scale * 100f) + "% to fit.");
                return copy;
            }
            why = wallHit != null ? "wall " + wallHit.name : "keep-clear area " + blockIdx;
            Object.DestroyImmediate(copy);
        }
        Warn("  " + label + " (" + src.name + ") does not fit (" + why + "); left out.");
        return null;
    }

    static void Rug(Vector3 centre, Vector2 size, Color c)
    {
        BoxPiece("Rug", centre + Vector3.up * 0.012f, Quaternion.identity, new Vector3(size.x, 0.02f, size.y), nn => 0, new[] { Mat("Rug_" + ColorUtility.ToHtmlStringRGB(c), c, Look.Toon) }, false, 0, false);
    }

    // A wrapped present (visual only) with a ribbon cross.
    static void Present(Vector3 floor, Vector3 size, Color paper, Color ribbon, float yaw)
    {
        var rot = Quaternion.Euler(0f, yaw, 0f);
        var p = Mat("Paper_" + ColorUtility.ToHtmlStringRGB(paper), paper, Look.Toon);
        var r = Mat("Ribbon_" + ColorUtility.ToHtmlStringRGB(ribbon), ribbon, Look.Toon);
        Vector3 c = floor + Vector3.up * (size.y / 2f);
        BoxPiece("Present", c, rot, size, nn => 0, new[] { p }, false, 0, false);
        BoxPiece("Ribbon", c, rot, new Vector3(size.x + 0.02f, size.y + 0.02f, 0.06f), nn => 0, new[] { r }, false, 0, false);
        BoxPiece("Ribbon", c, rot, new Vector3(0.06f, size.y + 0.02f, size.z + 0.02f), nn => 0, new[] { r }, false, 0, false);
    }

    static void AddClients(RescueMission rescue)
    {
        var placements = new List<RandomRescuePlacement>();
        for (int i = 0; i < ClientSpots.Length; i++)
        {
            var go = new GameObject("HouseClient" + (i + 1));
            go.transform.SetParent(wing, false);
            go.transform.position = ClientSpots[i];
            go.transform.rotation = Quaternion.Euler(0f, ClientYaw[i], 0f);
            var p = go.AddComponent<RandomRescuePlacement>();
            p.isStatic = true;
            p.noNavMesh = true;   // the cottage has no navmesh; they wait to be carried out
            placements.Add(p);
        }
        var so = new SerializedObject(rescue);
        foreach (string list in new[] { "RandomVicPlacementA", "RandomVicPlacementsB", "RandomVicPlacementsC", "RandomVicPlacementsD" })
        {
            var prop = so.FindProperty(list);
            if (prop == null || prop.arraySize == 0) continue;
            for (int k = placements.Count - 1; k >= 0; k--)
            {
                prop.InsertArrayElementAtIndex(0);
                prop.GetArrayElementAtIndex(0).objectReferenceValue = placements[k];
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        string before = string.Join(",", rescue.victimsToSpawn.Select(v => v.ToString()).ToArray());
        for (int k = 0; k < rescue.victimsToSpawn.Count; k++) rescue.victimsToSpawn[k] += placements.Count;
        for (int k = 0; k < rescue.minRescueToWin.Count && k < rescue.victimsToSpawn.Count; k++)
            rescue.minRescueToWin[k] = Mathf.Min(rescue.minRescueToWin[k] + 1, rescue.victimsToSpawn[k]);
        EditorUtility.SetDirty(rescue);
        Log("Clients: +3 in the house (walk-in pantry behind closet doors, ensuite behind the shower wall, third-floor gift-room nook), first in every client list. victimsToSpawn " + before + " -> " +
            string.Join(",", rescue.victimsToSpawn.Select(v => v.ToString()).ToArray()) + ", minRescueToWin -> " +
            string.Join(",", rescue.minRescueToWin.Select(v => v.ToString()).ToArray()));
    }

    static void AddBonusCash(Scene scene)
    {
        var src = AllInScene<Transform>(scene).FirstOrDefault(t => t.name == "PileOfMoney" && t.parent == null);
        if (src == null) { Warn("No PileOfMoney to copy."); return; }
        int i = 0;
        foreach (var p in CashSpots)
        {
            var copy = Object.Instantiate(src.gameObject);
            copy.name = "PileOfMoney (Cottage " + (++i) + ")";
            SceneManager.MoveGameObjectToScene(copy, src.gameObject.scene);
            copy.transform.position = p;
            copy.transform.rotation = Quaternion.Euler(0f, 25f * i, 0f) * src.rotation;
        }
        Log("Bonus cash: +2 (office closet, study closet), both behind closet doors.");
    }

    // Inside the cottage's rooms or the bridge's tube?
    static bool InCottageOrBridge(Vector3 p)
    {
        if (p.x > AX0 + 0.05f && p.x < AX1 - 0.05f && p.z > AZ0 + 0.05f && p.z < AZ1 - 0.05f && p.y > F0 && p.y < TOP - 0.15f) return true;
        if (p.x > BX0 - 0.05f && p.x < BX1 + 0.3f && p.z > BZ0 + 0.05f && p.z < BZ1 - 0.05f)
        {
            float f = BridgeFloorAt(Mathf.Min(p.x, BX1));
            return p.y > f - 0.25f && p.y < f + BHEIGHT;
        }
        return false;
    }

    // Adds fire cells for the cottage and bridge without touching the house's baked cells (see
    // PROJECT.md). The house's cells are pre-loaded so the flood stops at them; outside doors,
    // windows and the bridge window are plugged with temporary blocks; a seed goes in every room.
    // Any new cell outside the cottage/bridge volume is removed at once (its spot stays marked so
    // it is not made again) and its neighbours get a wall on that side, so the fire stays indoors
    // even where a wall falls between two grid cells. New cells are linked both ways.
    static void AddWingFireCells(FireGridManager grid, Mission mission)
    {
        var refField = typeof(FireObject).GetField("fireGridManagerRef", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var existing = grid.GetComponentsInChildren<FireObject>(true);
        grid.fireObjectPositions.Clear();
        foreach (var e in existing)
        {
            if (e.cell == null) e.cell = new SimulationCell();
            e.cell.position = e.transform.position;
            if (e.neighborObjs == null || e.neighborObjs.Length != 6) e.neighborObjs = new FireObject[6];
            if (refField != null) refField.SetValue(e, grid);
            var key = Vector3Int.FloorToInt(e.transform.position);
            if (!grid.fireObjectPositions.ContainsKey(key)) grid.fireObjectPositions.Add(key, e);
        }
        Vector3 align = existing.Length > 0 ? existing[0].transform.position : new Vector3(0.1f, 0.1f, 0.1f);
        float ox = align.x - Mathf.Floor(align.x), oy = align.y - Mathf.Floor(align.y), oz = align.z - Mathf.Floor(align.z);
        System.Func<Vector3, Vector3> snap = v => new Vector3(Mathf.Floor(v.x - ox) + ox, Mathf.Floor(v.y - oy) + oy, Mathf.Floor(v.z - oz) + oz);

        var plugs = new List<GameObject>();
        foreach (var kv in plugsFor)
        {
            if (kv.Key == null) continue;
            Bounds fb = RenderBounds(kv.Key);
            bool alongX = Mathf.Abs(kv.Value.x) < 0.5f;
            var plug = new GameObject("FirePlug");
            plug.layer = terrainLayer;
            plug.transform.position = fb.center;
            plug.AddComponent<BoxCollider>().size = alongX ? new Vector3(fb.size.x + 0.12f, fb.size.y + 0.12f, Mathf.Max(fb.size.z, WALL) + 0.1f)
                                                           : new Vector3(Mathf.Max(fb.size.x, WALL) + 0.1f, fb.size.y + 0.12f, fb.size.z + 0.12f);
            plugs.Add(plug);
        }
        Physics.SyncTransforms();

        grid.fireObjects = new List<FireObject>();
        grid.fireCells.Clear();
        grid.newFireObjects = new List<GameObject>();
        var seeds = new List<Vector3>();
        foreach (var y in new[] { F0 + 1.5f, F1 + 1.5f, F2 + 1.5f })
            foreach (var xz in new[] { new Vector2(62f, 5f), new Vector2(62f, 13.5f), new Vector2(59f, 18.6f), new Vector2(68.3f, 4.5f), new Vector2(68.3f, 8f),
                                       new Vector2(68.3f, 18f), new Vector2(73f, 5.5f), new Vector2(77.3f, 3.6f), new Vector2(75f, 12f), new Vector2(75f, 17.5f),
                                       new Vector2(58.8f, 3.2f), new Vector2(59.5f, 16.8f), new Vector2(64f, 18.5f), new Vector2(67.2f, 11f), new Vector2(69.4f, 11f) })
                seeds.Add(new Vector3(xz.x, y, xz.y));
        seeds.Add(new Vector3(51.8f, BFLOOR + 1.5f, 8f));
        seeds.Add(new Vector3(55f, BridgeFloorAt(55f) + 1.5f, 8f));
        foreach (var s in seeds)
        {
            var p = snap(s);
            var key = Vector3Int.FloorToInt(p);
            if (grid.fireObjectPositions.ContainsKey(key) || !InCottageOrBridge(p)) continue;
            if (Physics.CheckBox(p, Vector3.one * 0.2f, Quaternion.identity, 1 << terrainLayer, QueryTriggerInteraction.Ignore)) continue;
            var go = Object.Instantiate(grid.FireObjectPrefab, p, Quaternion.identity, grid.transform);
            var fo = go.GetComponent<FireObject>();
            fo.Initilize(grid);
            grid.newFireObjects.Add(go);
            grid.fireObjects.Add(fo);
            grid.fireCells.Add(fo.cell);
            grid.fireObjectPositions.Add(key, fo);
            var marker = new GameObject("FireGridStart (House)");
            marker.transform.SetParent(mission.transform, false);
            marker.transform.position = p;
            mission.fireStartPoints.Add(marker);
        }
        int guard = 0, outside = 0;
        const int Cap = 9000;
        while (grid.newFireObjects.Count > 0 && guard++ < 3000 && grid.fireObjects.Count < Cap)
        {
            int before = grid.fireObjects.Count;
            grid.DoGenerateStep();
            // drop the cells this step made outside the cottage/bridge
            for (int i = grid.fireObjects.Count - 1; i >= before; i--)
            {
                var f = grid.fireObjects[i];
                if (InCottageOrBridge(f.transform.position)) continue;
                var key = Vector3Int.FloorToInt(f.transform.position);
                grid.fireObjectPositions[key] = null;
                grid.newFireObjects.Remove(f.gameObject);
                grid.fireCells.Remove(f.cell);
                grid.fireObjects.RemoveAt(i);
                Object.DestroyImmediate(f.gameObject);
                outside++;
            }
        }
        foreach (var plug in plugs) Object.DestroyImmediate(plug);
        Physics.SyncTransforms();

        // cells next to a removed spot get a wall on that side
        int walled = 0;
        foreach (var f in grid.fireObjects)
            for (int i = 0; i < 6; i++)
            {
                FireObject n;
                var key = Vector3Int.FloorToInt(f.cell.position + DirectionFlagUtility.IndexToVector(i) * SimulationCell.cellLength);
                if (grid.fireObjectPositions.TryGetValue(key, out n) && n == null)
                {
                    var flag = DirectionFlagUtility.IndexToDirectionFlag(i);
                    f.wallDirections |= flag;
                    f.cell.WallDirections |= flag;
                    f.postDestructionDirections |= flag;
                    if (f.material == null && wallProps != null) f.material = wallProps.flammableMaterial;
                    walled++;
                }
            }
        foreach (var key in grid.fireObjectPositions.Where(kv => kv.Value == null).Select(kv => kv.Key).ToList()) grid.fireObjectPositions.Remove(key);
        foreach (var f in grid.fireObjects) f.ReconnectPass();
        Log("Fire cells: +" + grid.fireObjects.Count + " in the house and bridge (house keeps its " + existing.Length + "); " + outside +
            " cells outside the walls were dropped and " + walled + " cell sides walled off" + (grid.fireObjects.Count >= Cap ? " (cap reached!)" : "") + ".");
        foreach (var storage in Object.FindObjectsOfType<FireGridStartDataStorage>())
        {
            Log("Removed the precalculated fire start on '" + storage.name + "' (the game now lights the fire starters itself).");
            Object.DestroyImmediate(storage);
        }
        grid.fireObjects.Clear();
        grid.fireCells.Clear();
        grid.fireObjectPositions.Clear();
        grid.newFireObjects.Clear();
        EditorUtility.SetDirty(grid);
    }
}
#endif
