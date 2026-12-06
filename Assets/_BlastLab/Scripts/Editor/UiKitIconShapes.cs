using System;
using BlastLab.Presentation;
using static BlastLab.Editor.SdfRaster;

namespace BlastLab.Editor
{
    /// <summary>
    /// Distance functions of the UI kit icons: one function per <see cref="UiIcon"/>, drawn on a 96 px cell in a
    /// y-down design space. Style: 8 px strokes with round caps, white on transparent, geometric "technical" look,
    /// content kept inside ~14..82 px so icons share one optical size. Only abstract game symbols: the charge is
    /// an energy orb, the target is plain concentric rings.
    /// </summary>
    public static class UiKitIconShapes
    {
        public const int CellSize = 96;
        private const float S = 8f; // stroke width
        private const float C = 48f; // cell centre
        private const float Head = 15f; // arrowhead arm length

        private static readonly float[] BoltPoints = { 52f, 10f, 70f, 10f, 57f, 39f, 73f, 39f, 40f, 87f, 46f, 55f, 27f, 55f };
        private static readonly float[] TrashBody = { 26f, 34f, 70f, 34f, 66f, 82f, 30f, 82f };
        private static readonly float[] StarPoints = BuildStar(48f, 51f, 38f, 17f);

        /// <summary>The shape of an icon, or null for <see cref="UiIcon.None"/>.</summary>
        public static Func<float, float, float> Get(UiIcon icon)
        {
            switch (icon)
            {
                case UiIcon.Rotate: return Rotate;
                case UiIcon.Delete: return Delete;
                case UiIcon.Undo: return Undo;
                case UiIcon.Redo: return Redo;
                case UiIcon.Duplicate: return Duplicate;
                case UiIcon.Launch: return Launch;
                case UiIcon.Build: return Build;
                case UiIcon.Reset: return Reset;
                case UiIcon.Slow: return Slow;
                case UiIcon.Normal: return Normal;
                case UiIcon.Pause: return Pause;
                case UiIcon.Play: return Play;
                case UiIcon.Settings: return Settings;
                case UiIcon.Save: return Save;
                case UiIcon.Load: return Load;
                case UiIcon.Back: return Back;
                case UiIcon.Close: return Close;
                case UiIcon.Check: return Check;
                case UiIcon.Star: return Star;
                case UiIcon.StarEmpty: return StarEmpty;
                case UiIcon.Lock: return Lock;
                case UiIcon.Charge: return Charge;
                case UiIcon.Target: return Target;
                case UiIcon.Next: return Next;
                case UiIcon.Retry: return Retry;
                case UiIcon.Menu: return Menu;
                default: return null;
            }
        }

        /// <summary>Clockwise circular arrow.</summary>
        public static float Rotate(float x, float y) => CircularArrow(x, y, clockwise: true);

        /// <summary>Trash can: lid with a handle, tapered body with two slots.</summary>
        public static float Delete(float x, float y)
        {
            var lid = Capsule(x, y, 18f, 24f, 78f, 24f, S);
            var handle = InnerStroke(RoundedRect(x, y, C, 17f, 11f, 8f, 4f), 6f);
            handle = Subtract(handle, RoundedRect(x, y, C, 26f, 20f, 4f, 0f)); // open at the bottom, sits on the lid
            var body = Polygon(x, y, TrashBody) - 2f;
            body = Subtract(body, Capsule(x, y, 40f, 46f, 40f, 70f, 6f));
            body = Subtract(body, Capsule(x, y, 56f, 46f, 56f, 70f, 6f));
            return Union(lid, handle, body);
        }

        /// <summary>Hooked arrow pointing left.</summary>
        public static float Undo(float x, float y) => Hook(x, y);

        /// <summary>Hooked arrow pointing right (mirrored Undo).</summary>
        public static float Redo(float x, float y) => Hook(CellSize - x, y);

        /// <summary>Two overlapping rounded squares; the front one hides the back one.</summary>
        public static float Duplicate(float x, float y)
        {
            var front = RoundedRect(x, y, 40f, 56f, 22f, 22f, 8f);
            var back = InnerStroke(RoundedRect(x, y, 58f, 38f, 22f, 22f, 8f), S);
            back = Subtract(back, front - 6f);
            var frontOutline = InnerStroke(front, S);
            var plus = Union(Capsule(x, y, 40f, 48f, 40f, 64f, 6f), Capsule(x, y, 32f, 56f, 48f, 56f, 6f));
            return Union(back, frontOutline, plus);
        }

        /// <summary>Lightning bolt: "activate".</summary>
        public static float Launch(float x, float y) => Polygon(x, y, BoltPoints) - 1.5f;

        /// <summary>Three stacked blocks.</summary>
        public static float Build(float x, float y)
        {
            var left = RoundedRect(x, y, 31f, 68f, 14f, 11f, 4f);
            var right = RoundedRect(x, y, 65f, 68f, 14f, 11f, 4f);
            var top = RoundedRect(x, y, C, 39f, 14f, 11f, 4f);
            return Union(left, right, top);
        }

        /// <summary>Counter-clockwise circular arrow around a square: put the layout back.</summary>
        public static float Reset(float x, float y)
        {
            var arrow = CircularArrow(x, y, clockwise: false);
            return Union(arrow, RoundedRect(x, y, C, 50f, 8f, 8f, 2f));
        }

        /// <summary>Speed gauge with the needle low.</summary>
        public static float Slow(float x, float y) => Gauge(x, y, 205f);

        /// <summary>Speed gauge with the needle high.</summary>
        public static float Normal(float x, float y) => Gauge(x, y, 305f);

        public static float Pause(float x, float y) =>
            Union(RoundedRect(x, y, 34f, C, 8f, 26f, 4f), RoundedRect(x, y, 62f, C, 8f, 26f, 4f));

        public static float Play(float x, float y) => Triangle(x, y, 32f, 22f, 32f, 74f, 74f, 48f) - 3f;

        /// <summary>Eight-tooth gear with a hole.</summary>
        public static float Settings(float x, float y)
        {
            var dx = x - C;
            var dy = y - C;
            var angle = MathF.Atan2(dy, dx);
            const float sector = MathF.PI / 4f;
            var local = angle - MathF.Round(angle / sector) * sector;
            var radius = Length(dx, dy);
            var tx = MathF.Cos(local) * radius;
            var ty = MathF.Sin(local) * radius;
            var tooth = RoundedRect(tx, ty, 32f, 0f, 7f, 7f, 2.5f);
            var body = Circle(x, y, C, C, 27f);
            var gear = Union(body, tooth);
            return Subtract(gear, Circle(x, y, C, C, 11f));
        }

        /// <summary>Arrow down into a tray.</summary>
        public static float Save(float x, float y)
        {
            var shaft = Capsule(x, y, C, 14f, C, 54f, S);
            var head = Chevron(x, y, C, 56f, 0f, 1f, Head, S);
            return Union(Tray(x, y), shaft, head);
        }

        /// <summary>Arrow up out of a tray.</summary>
        public static float Load(float x, float y)
        {
            var shaft = Capsule(x, y, C, 58f, C, 18f, S);
            var head = Chevron(x, y, C, 16f, 0f, -1f, Head, S);
            return Union(Tray(x, y), shaft, head);
        }

        public static float Back(float x, float y) =>
            Union(Capsule(x, y, 24f, C, 74f, C, S), Chevron(x, y, 22f, C, -1f, 0f, 22f, S));

        public static float Close(float x, float y) =>
            Union(Capsule(x, y, 26f, 26f, 70f, 70f, S), Capsule(x, y, 70f, 26f, 26f, 70f, S));

        public static float Check(float x, float y) =>
            Union(Capsule(x, y, 22f, 50f, 40f, 68f, S + 1f), Capsule(x, y, 40f, 68f, 74f, 30f, S + 1f));

        public static float Star(float x, float y) => Polygon(x, y, StarPoints) - 2f;

        public static float StarEmpty(float x, float y) => InnerStroke(Polygon(x, y, StarPoints) - 2f, 7f);

        /// <summary>Padlock with a keyhole.</summary>
        public static float Lock(float x, float y)
        {
            var shackle = Union(
                ArcStroke(x, y, C, 36f, 15f, 180f, 180f, S),
                Capsule(x, y, 33f, 36f, 33f, 46f, S),
                Capsule(x, y, 63f, 36f, 63f, 46f, S));
            var body = RoundedRect(x, y, C, 63f, 25f, 19f, 6f);
            var keyhole = Union(Circle(x, y, C, 59f, 5f), Capsule(x, y, C, 60f, C, 71f, 5f));
            return Union(shackle, Subtract(body, keyhole));
        }

        /// <summary>Abstract energy orb: solid core inside a four-segment ring.</summary>
        public static float Charge(float x, float y)
        {
            var core = Circle(x, y, C, C, 18f);
            var ring = ArcStroke(x, y, C, C, 32f, -75f, 60f, S);
            ring = Union(ring, ArcStroke(x, y, C, C, 32f, 15f, 60f, S));
            ring = Union(ring, ArcStroke(x, y, C, C, 32f, 105f, 60f, S));
            ring = Union(ring, ArcStroke(x, y, C, C, 32f, 195f, 60f, S));
            return Union(core, ring);
        }

        /// <summary>Concentric rings with a centre dot.</summary>
        public static float Target(float x, float y)
        {
            var outer = Annular(Circle(x, y, C, C, 33f), S);
            var inner = Annular(Circle(x, y, C, C, 18f), S);
            return Union(outer, inner, Circle(x, y, C, C, 6f));
        }

        /// <summary>Play triangle with a bar: "next".</summary>
        public static float Next(float x, float y) =>
            Union(Triangle(x, y, 26f, 25f, 26f, 71f, 60f, 48f) - 3f, RoundedRect(x, y, 69f, C, 5f, 25f, 3f));

        /// <summary>Counter-clockwise circular arrow.</summary>
        public static float Retry(float x, float y) => CircularArrow(x, y, clockwise: false);

        public static float Menu(float x, float y) =>
            Union(Capsule(x, y, 22f, 26f, 74f, 26f, S), Capsule(x, y, 22f, C, 74f, C, S), Capsule(x, y, 22f, 70f, 74f, 70f, S));

        // ---------- Shared parts ----------

        private static float CircularArrow(float x, float y, bool clockwise)
        {
            const float radius = 28f;
            const float cy = 50f;
            // A 290° arc with the gap at the top; the head sits at the end the arrow travels to.
            float start;
            float sweep;
            if (clockwise)
            {
                start = -55f;
                sweep = 290f;
            }
            else
            {
                start = 235f;
                sweep = -290f;
            }
            var arc = ArcStroke(x, y, C, cy, radius, start, sweep, S);
            var end = (start + sweep) * (MathF.PI / 180f);
            var ex = C + MathF.Cos(end) * radius;
            var ey = cy + MathF.Sin(end) * radius;
            var sign = clockwise ? 1f : -1f;
            var tx = -MathF.Sin(end) * sign;
            var ty = MathF.Cos(end) * sign;
            // Move the tip slightly forward along the tangent so the arc ends inside the head.
            return Union(arc, Chevron(x, y, ex + tx * 4f, ey + ty * 4f, tx, ty, Head, S));
        }

        private static float Hook(float x, float y)
        {
            var top = Capsule(x, y, 24f, 36f, 56f, 36f, S);
            var bend = ArcStroke(x, y, 56f, 55f, 19f, -90f, 180f, S);
            var bottom = Capsule(x, y, 56f, 74f, 36f, 74f, S);
            var head = Chevron(x, y, 21f, 36f, -1f, 0f, Head, S);
            return Union(Union(top, bend), bottom, head);
        }

        private static float Tray(float x, float y) =>
            Union(Capsule(x, y, 20f, 64f, 20f, 80f, S), Capsule(x, y, 20f, 80f, 76f, 80f, S), Capsule(x, y, 76f, 80f, 76f, 64f, S));

        private static float Gauge(float x, float y, float needleDeg)
        {
            const float cy = 56f;
            var dial = ArcStroke(x, y, C, cy, 32f, 150f, 240f, S);
            var a = needleDeg * (MathF.PI / 180f);
            var needle = Capsule(x, y, C, cy, C + MathF.Cos(a) * 21f, cy + MathF.Sin(a) * 21f, S);
            return Union(dial, needle, Circle(x, y, C, cy, 7f));
        }

        private static float[] BuildStar(float cx, float cy, float outer, float inner)
        {
            var points = new float[20];
            for (var i = 0; i < 10; i++)
            {
                var radius = i % 2 == 0 ? outer : inner;
                var angle = (-90f + i * 36f) * (MathF.PI / 180f);
                points[i * 2] = cx + MathF.Cos(angle) * radius;
                points[i * 2 + 1] = cy + MathF.Sin(angle) * radius;
            }
            return points;
        }
    }
}
