using UnityEngine;


namespace DonkaPhiPisa.FratHouse.EditorTools
{
    /// <summary>
    /// Extra clutter for the frat house. Same partial class as FratHouseBuilder, so it uses the same
    /// helpers (Group, Box, Cyl) and materials. Called from Build() right after FurnishYard.
    /// </summary>
    public static partial class FratHouseBuilder
    {
        /// <summary>
        /// Clutter for the upstairs bedrooms (nightstands, clothes, trash, posters), bottles on the bar and the kitchen counter.
        /// (Its call in Build() is commented out right now.)
        /// </summary>
        private static void FurnishDetails(Transform p)
        {
            Transform g = Group(p, "Extra details", Vector3.zero);

            // ---- bedroom 1 (x 0-7, z 12-18) ----
            DetailNightstand(g, new Vector3(2.1f, U, 13.2f));
            DetailNightstand(g, new Vector3(2.1f, U, 15.9f));
            DetailClothesPile(g, new Vector3(4.2f, U, 16.0f), 20f);
            DetailClothesPile(g, new Vector3(3.4f, U, 13.4f), 70f);
            DetailTrashCan(g, new Vector3(6.6f, U, 13.2f));
            DetailWallPoster(g, new Vector3(0.14f, U + 1.7f, 16.0f), true, "SignBoard");

            // ---- bedroom 2 (x 13-20, z 12-18) ----
            DetailNightstand(g, new Vector3(17.9f, U, 13.2f));
            DetailNightstand(g, new Vector3(17.9f, U, 15.9f));
            DetailClothesPile(g, new Vector3(16.2f, U, 16.0f), -30f);
            DetailClothesPile(g, new Vector3(15.4f, U, 13.4f), 110f);
            DetailTrashCan(g, new Vector3(13.4f, U, 13.2f));
            DetailWallPoster(g, new Vector3(19.86f, U + 1.7f, 16.0f), true, "Maroon");

            // ---- party room bar: bottles along the counter top (counter x 1.25-1.95, z 1.9-9.5) ----
            for (int i = 0; i < 8; i++)
                Cyl(g, "Bar bottle", new Vector3(1.6f, U + 1.145f, 2.4f + i * 0.85f), 0.035f, 0.22f,
                    i % 2 == 0 ? "Felt" : "Cardboard", false);

            // ---- kitchen counter (x 19.55, z 0.5-10.5): pizza box and a few bottles ----
            Box(g, "Counter pizza box", new Vector3(19.55f, G + 0.96f, 8.3f), new Vector3(0.42f, 0.04f, 0.42f),
                "Cardboard", false, Quaternion.Euler(0f, 18f, 0f));
            for (int i = 0; i < 3; i++)
                Cyl(g, "Counter bottle", new Vector3(19.4f + i * 0.12f, G + 0.96f, 9.5f + i * 0.1f), 0.035f, 0.22f,
                    "Felt", false);
        }

        private static void DetailNightstand(Transform p, Vector3 pos)
        {
            Transform g = Group(p, "Nightstand", pos);
            Box(g, "Body", new Vector3(0f, 0.25f, 0f), new Vector3(0.45f, 0.5f, 0.4f), "Wood");
            Cyl(g, "Lamp base", new Vector3(0f, 0.5f, 0f), 0.06f, 0.03f, "Black", false);
            Cyl(g, "Lamp shade", new Vector3(0f, 0.53f, 0f), 0.11f, 0.2f, "Lampshade", false);
        }

        private static void DetailClothesPile(Transform p, Vector3 pos, float yaw)
        {
            Transform g = Group(p, "Clothes pile", pos, yaw);
            Box(g, "Shirt", new Vector3(0f, 0.02f, 0f), new Vector3(0.45f, 0.04f, 0.35f), "Fabric", false);
            Box(g, "Hoodie", new Vector3(0.05f, 0.06f, 0.03f), new Vector3(0.38f, 0.05f, 0.3f), "Maroon", false,
                Quaternion.Euler(0f, 25f, 0f));
            Box(g, "Jeans", new Vector3(-0.08f, 0.1f, -0.02f), new Vector3(0.5f, 0.05f, 0.2f), "FabricRed", false,
                Quaternion.Euler(0f, -35f, 0f));
        }

        private static void DetailTrashCan(Transform p, Vector3 pos)
        {
            Transform g = Group(p, "Trash can", pos);
            Cyl(g, "Can", Vector3.zero, 0.2f, 0.55f, "Metal");
            Box(g, "Crumpled paper", new Vector3(0.35f, 0.04f, 0.1f), new Vector3(0.1f, 0.08f, 0.1f), "Paper", false,
                Quaternion.Euler(10f, 40f, 20f));
            Box(g, "Crumpled paper", new Vector3(-0.3f, 0.04f, 0.25f), new Vector3(0.1f, 0.08f, 0.1f), "Paper", false,
                Quaternion.Euler(30f, 10f, 5f));
        }

        // A poster stuck to a wall. onSideWall = true for walls facing along x (left/right walls).</summary>
        private static void DetailWallPoster(Transform p, Vector3 pos, bool onSideWall, string mat)
        {
            Vector3 size = onSideWall ? new Vector3(0.02f, 0.9f, 0.6f) : new Vector3(0.6f, 0.9f, 0.02f);
            Box(p, "Poster", pos, size, mat, false);
        }
    }
}