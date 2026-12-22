using System;
using System.Collections.Generic;
using UnityEngine;

namespace AmbientCritters
{
    /// <summary>
    /// AnimatedSprite as critters use it: a frame index on a sheet of equal cells (UpdateSourceRect:
    /// x = frame * width % sheet width, y = frame * width / sheet width * height) and a list of
    /// AnimationFrames played by animateOnce. A frame's behaviour runs when the frame starts unless
    /// it was made "at end of frame" (FarmerSprite.AnimationFrame.behaviorAtEndOfFrame).
    /// </summary>
    internal sealed class CritterSprite
    {
        internal readonly struct Frame
        {
            public readonly int Index;
            public readonly float Milliseconds;
            public readonly Action Start, End;

            public Frame(int index, float milliseconds, Action behaviour = null, bool atEnd = false)
            {
                Index = index;
                Milliseconds = milliseconds;
                Start = atEnd ? null : behaviour;
                End = atEnd ? behaviour : null;
            }
        }

        private readonly List<Frame> animation = new();
        private int animationIndex;
        private float timer;
        internal readonly int Width, Height;
        internal int CurrentFrame, OldFrame;
        internal bool Loop = true;

        internal CritterSprite(int frame, int width, int height)
        {
            CurrentFrame = frame;
            Width = width;
            Height = height;
        }

        /// <summary>CurrentAnimation != null.</summary>
        internal bool Animating => animation.Count > 0;

        internal void SetAnimation(List<Frame> frames)
        {
            animation.Clear();
            animation.AddRange(frames);
            OldFrame = CurrentFrame;
            animationIndex = 0;
            if (animation.Count == 0) return;
            timer = animation[0].Milliseconds;
            CurrentFrame = animation[0].Index;
        }

        /// <summary>CurrentAnimation = null.</summary>
        internal void StopAnimation() => animation.Clear();

        /// <summary>AnimatedSprite.animateOnce: true when there is no animation or it just ended.</summary>
        internal bool AnimateOnce(float milliseconds)
        {
            if (animation.Count == 0) return true;
            timer -= milliseconds;
            if (timer > 0f) return false;
            Action end = animation[animationIndex].End;
            if (end != null)
            {
                end();
                if (animation.Count == 0)
                {
                    CurrentFrame = OldFrame;
                    return true;
                }
            }
            animationIndex++;
            if (animationIndex >= animation.Count)
            {
                if (Loop) animationIndex = 0;
                else
                {
                    CurrentFrame = OldFrame;
                    animation.Clear();
                    return true;
                }
            }
            animation[animationIndex].Start?.Invoke();
            if (animation.Count > 0)
            {
                animationIndex = Mathf.Min(animationIndex, animation.Count - 1);
                timer = animation[animationIndex].Milliseconds;
                CurrentFrame = animation[animationIndex].Index;
            }
            return false;
        }

        /// <summary>The current frame cut from the sheet (centred pivot, 16 pixels to a tile).</summary>
        internal Sprite Cut(Texture2D sheet)
        {
            if (sheet == null || CurrentFrame < 0) return null;
            int x = CurrentFrame * Width % sheet.width;
            int y = CurrentFrame * Width / sheet.width * Height;
            if (y + Height > sheet.height) return null;
            return AtlasSprites.FromTop(sheet, x, y, Width, Height, new Vector2(0.5f, 0.5f));
        }
    }

    /// <summary>
    /// The objects that show one critter. Positions are given the way the original draws them:
    /// global pixels at 64 to a tile, the top-left corner of the drawn rectangle, a scale where 4
    /// is one sprite pixel to a sixteenth of a tile, and a rotation about that corner.
    /// </summary>
    internal sealed class CritterView
    {
        internal readonly GameObject Root;
        private Transform frame;
        private SpriteRenderer body, shadow;

        internal CritterView(Transform parent, string name)
        {
            Root = new GameObject(name);
            Root.transform.SetParent(parent, false);
        }

        internal void DrawSprite(CritterWorld world, Sprite sprite, Vector2 drawPixels, int pixelWidth, int pixelHeight,
            float scale, bool flipX, int order, Color color, float rotation = 0f, bool flipY = false)
        {
            if (body == null)
            {
                frame = new GameObject("Frame").transform;
                frame.SetParent(Root.transform, false);
                body = new GameObject("Sprite").AddComponent<SpriteRenderer>();
                body.transform.SetParent(frame, false);
            }
            body.enabled = sprite != null;
            if (sprite == null) return;
            frame.position = world.ToWorld(drawPixels);
            frame.rotation = Quaternion.Euler(0f, 0f, -rotation * Mathf.Rad2Deg);
            body.transform.localPosition = new Vector3(pixelWidth * scale / 128f, -pixelHeight * scale / 128f, 0f);
            // The drawn rectangle is pixelWidth * scale / 64 tiles wide, whatever the sprite's own size.
            Vector3 natural = sprite.bounds.size;
            body.transform.localScale = new Vector3(pixelWidth * scale / 64f / Mathf.Max(0.0001f, natural.x),
                pixelHeight * scale / 64f / Mathf.Max(0.0001f, natural.y), 1f);
            body.sprite = sprite;
            body.flipX = flipX;
            body.flipY = flipY;
            body.sortingOrder = order;
            body.color = color;
        }

        /// <summary>Game1.shadowTexture drawn about its centre.</summary>
        internal void DrawShadow(CritterWorld world, Vector2 centerPixels, float scale, int order, float alpha = 1f)
        {
            Sprite sprite = world.ShadowSprite;
            if (shadow == null)
            {
                if (sprite == null) return;
                shadow = new GameObject("Shadow").AddComponent<SpriteRenderer>();
                shadow.transform.SetParent(Root.transform, false);
            }
            shadow.enabled = scale > 0f;
            shadow.sprite = sprite;
            shadow.transform.position = world.ToWorld(centerPixels);
            shadow.transform.localScale = new Vector3(scale / 4f, scale / 4f, 1f);
            shadow.sortingOrder = order;
            shadow.color = new Color(1f, 1f, 1f, alpha);
        }

        internal void HideShadow()
        {
            if (shadow != null) shadow.enabled = false;
        }
    }

    /// <summary>Critter: a 32x32 frame of TileSheets/critters at a position in global pixels.</summary>
    internal abstract class Critter
    {
        internal const float Gravity = 0.25f;
        internal Vector2 Position, StartingPosition;
        internal int BaseFrame;
        internal CritterSprite Sprite;
        internal bool Flip;
        internal float GravityAffectedDY, YOffset, YJumpOffset;
        internal CritterView View;

        protected Critter() { }

        protected Critter(int baseFrame, Vector2 position)
        {
            BaseFrame = baseFrame;
            Position = position;
            Sprite = new CritterSprite(baseFrame, 32, 32);
            StartingPosition = position;
        }

        internal virtual string Name => GetType().Name;

        internal virtual Rect BoundingBox(int xOffset, int yOffset) =>
            new(Position.x - 32f + xOffset, Position.y - 16f + yOffset, 64f, 32f);

        /// <summary>Critter.update: true when the critter is done and is removed.</summary>
        internal virtual bool Update(float milliseconds, CritterWorld world)
        {
            Sprite?.AnimateOnce(milliseconds);
            if (GravityAffectedDY < 0f || YJumpOffset < 0f)
            {
                YJumpOffset += GravityAffectedDY;
                GravityAffectedDY += Gravity;
            }
            return world.IsOffMap(Position);
        }

        internal abstract void Render(CritterWorld world);

        /// <summary>
        /// Critter.draw: the frame 64 pixels left of and 128 above the position (its feet), and the
        /// shadow at the feet shrinking as the critter rises.
        /// </summary>
        protected void DrawCritter(CritterWorld world, bool aboveFrontLayer, Color? tint = null)
        {
            int order = aboveFrontLayer ? world.AboveFrontOrder(Position.y) : world.Order(Position.y + Position.x / 10f);
            View.DrawSprite(world, Sprite.Cut(world.Sheet), Position + new Vector2(-64f, YJumpOffset - 128f + YOffset),
                Sprite.Width, Sprite.Height, 4f, Flip, order, tint ?? Color.white);
            View.DrawShadow(world, Position + new Vector2(0f, -4f), 3f + Mathf.Max(-3f, (YJumpOffset + YOffset) / 64f),
                aboveFrontLayer ? order - 1 : world.Order(Position.y - 1f) - 1);
        }
    }

    /// <summary>
    /// A TemporaryAnimatedSprite a critter leaves behind: the splash where a frog or crab dives
    /// (animations row 28) and the ripple of a swimming gull (animations 0,0 eight frames).
    /// </summary>
    internal sealed class CritterEffect : Critter
    {
        private readonly Sprite[] frames;
        private readonly float interval, alphaFade, scaleChange;
        private readonly int loops;
        private readonly bool flipped, underCritters;
        private float timer, alpha = 1f, scale = 1f;
        private int frameIndex, loop;

        /// <param name="center">The centre of the 64x64 frame, in global pixels.</param>
        internal CritterEffect(Sprite[] frames, Vector2 center, float interval, int loops, bool flipped,
            float alphaFade, float scaleChange, bool underCritters)
        {
            this.frames = frames;
            Position = center;
            this.interval = interval;
            this.loops = Mathf.Max(1, loops);
            this.flipped = flipped;
            this.alphaFade = alphaFade;
            this.scaleChange = scaleChange;
            this.underCritters = underCritters;
        }

        internal override bool Update(float milliseconds, CritterWorld world)
        {
            if (frames == null || frames.Length == 0) return true;
            alpha -= alphaFade;
            scale += scaleChange;
            if (alpha <= 0f) return true;
            timer += milliseconds;
            if (timer < interval) return false;
            timer -= interval;
            if (++frameIndex < frames.Length) return false;
            frameIndex = 0;
            return ++loop >= loops;
        }

        internal override void Render(CritterWorld world)
        {
            if (frames == null || frames.Length == 0) return;
            Sprite sprite = frames[Mathf.Clamp(frameIndex, 0, frames.Length - 1)];
            int order = underCritters ? WorldSortOrder.LayerPaths + 5 : world.Order(Position.y + 32f);
            float size = 64f * scale;
            // Animations frames are 64 pixels drawn at scale 1: in DrawSprite terms 16-pixel cells at scale 4.
            View.DrawSprite(world, sprite, Position - new Vector2(size / 2f, size / 2f), 16, 16, 4f * scale,
                flipped, order, new Color(1f, 1f, 1f, alpha));
        }
    }
}
