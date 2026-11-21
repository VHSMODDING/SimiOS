using FSO.Client;
using FSO.Files.RC;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// The plumbob over the selected Sim, as in The Sims: a faceted green diamond (two six-sided pyramids, the upper
    /// one shorter), green when the Sim is in a good mood, orange in between, red in a bad one. The original game draws
    /// it itself (it is in none of its files), so it is built here, as a head object like the arrow it replaces.
    /// </summary>
    public static class Plumbob
    {
        private const int SIDES = 8;
        private const float RADIUS = 0.24f, TOP = 0.46f, BOTTOM = 0.92f; //(head object units, drawn 1.33x)
        private const float LOWER = 0.7f; //(the head object hangs 3.25 over the head: the plumbob floats just above it)

        private static DGRP3DMesh _Mesh;
        private static Texture2D Colour;
        private static int LastMood = int.MinValue;

        public static DGRP3DMesh Mesh
        {
            get
            {
                if (_Mesh == null) Build(GameFacade.GraphicsDevice);
                return _Mesh;
            }
        }

        private static void Build(GraphicsDevice gd)
        {
            Colour = new Texture2D(gd, 1, 1);
            Colour.SetData(new[] { new Color(60, 220, 60) });

            //every triangle with its own vertices: flat facets, as the game's
            var verts = new List<DGRP3DVert>();
            var top = new Vector3(0, TOP - LOWER, 0);
            var bottom = new Vector3(0, -BOTTOM - LOWER, 0);
            for (int i = 0; i < SIDES; i++)
            {
                var a0 = MathHelper.TwoPi * i / SIDES;
                var a1 = MathHelper.TwoPi * (i + 1) / SIDES;
                var p0 = new Vector3((float)Math.Cos(a0) * RADIUS, -LOWER, (float)Math.Sin(a0) * RADIUS);
                var p1 = new Vector3((float)Math.Cos(a1) * RADIUS, -LOWER, (float)Math.Sin(a1) * RADIUS);
                AddTri(verts, top, p1, p0);
                AddTri(verts, bottom, p0, p1);
            }

            var geom = new DGRP3DGeometry();
            geom.Pixel = Colour;
            geom.Verts = new VertexBuffer(gd, typeof(DGRP3DVert), verts.Count, BufferUsage.None);
            geom.Verts.SetData(verts.ToArray());
            var indices = new int[verts.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            geom.Indices = new IndexBuffer(gd, IndexElementSize.ThirtyTwoBits, indices.Length, BufferUsage.None);
            geom.Indices.SetData(indices);
            geom.PrimCount = indices.Length / 3;
            geom.Rendered = true;

            var mesh = new DGRP3DMesh(null, new FSO.Files.RC.OBJ(new MemoryStream()), gd);
            mesh.Name = "simios_plumbob";
            mesh.Geoms.Add(new Dictionary<Texture2D, DGRP3DGeometry> { { Colour, geom } });
            mesh.Geoms.Add(new Dictionary<Texture2D, DGRP3DGeometry>()); //(the head object shader shades by layer: two layers)
            _Mesh = mesh;
        }

        private static void AddTri(List<DGRP3DVert> verts, Vector3 a, Vector3 b, Vector3 c)
        {
            //wound like the game's meshes (drawn with clockwise culling): normal facing out
            var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            if (Vector3.Dot(n, (a + b + c) / 3 + new Vector3(0, LOWER, 0)) < 0) { var t = b; b = c; c = t; n = -n; }
            verts.Add(new DGRP3DVert(a, n, new Vector2(0.5f)));
            verts.Add(new DGRP3DVert(b, n, new Vector2(0.5f)));
            verts.Add(new DGRP3DVert(c, n, new Vector2(0.5f)));
        }

        /// <summary>The plumbob's colour for the selected Sim's mood (-100 to 100): red, orange, then green.</summary>
        public static void SetMood(int mood)
        {
            if (Colour == null || mood == LastMood) return;
            LastMood = mood;
            var t = MathHelper.Clamp((mood + 100) / 200f, 0, 1);
            Color red = new Color(225, 40, 30), orange = new Color(250, 160, 20), green = new Color(60, 220, 60);
            var c = t < 0.5f ? Color.Lerp(red, orange, t * 2) : Color.Lerp(orange, green, (t - 0.5f) * 2);
            Colour.SetData(new[] { c });
        }
    }
}
