using System.Collections.Generic;
using UnityEngine;
using F = AmbientCritters.CritterSprite.Frame;

namespace AmbientCritters
{
    /// <summary>Birdie: a small bird that pecks, hops and walks, and flies off when someone comes within 4 tiles.</summary>
    internal sealed class Birdie : Critter
    {
        internal const int BrownBird = 25, BlueBird = 45, GreenBird = 115, RedBird = 120;
        private const int Pecking = 0, FlyingAway = 1, Sleeping = 2, Stopped = 3, Walking = 4;
        private int state;
        private readonly float flightOffset;
        private float characterCheckTimer = 200f, walkTimer;
        private readonly CritterWorld world;

        internal Birdie(CritterWorld world, int tileX, int tileY, int startingIndex = BrownBird)
            : base(startingIndex, new Vector2(tileX * 64f, tileY * 64f))
        {
            this.world = world;
            Flip = world.Random.NextDouble() < 0.5;
            Position += new Vector2(32f, 32f);
            StartingPosition = Position;
            flightOffset = (float)world.Random.NextDouble() - 0.5f;
            state = Pecking;
        }

        private void Hop() => GravityAffectedDY = -2f;

        private void DonePecking() => state = world.Random.NextDouble() < 0.5 ? Pecking : Stopped;

        private void PlayFlap()
        {
            if (world.IsOnScreen(Position, 64)) GameAudio.Play("batFlap");
        }

        private void PlayPeck()
        {
            if (world.IsOnScreen(Position, 64)) GameAudio.Play("shiny4");
        }

        internal override bool Update(float ms, CritterWorld env)
        {
            if (YJumpOffset < 0f && state != FlyingAway)
            {
                if (!Flip && !env.IsColliding(BoundingBox(-2, 0))) Position.x -= 2f;
                else if (!env.IsColliding(BoundingBox(2, 0))) Position.x += 2f;
            }
            characterCheckTimer -= ms;
            if (characterCheckTimer < 0f)
            {
                bool near = env.FarmerOrCharacterWithin(Position / 64f, 4, out float characterX);
                characterCheckTimer = 200f;
                if (near && state != FlyingAway)
                {
                    if (env.Random.NextDouble() < 0.85) GameAudio.Play("SpringBirds");
                    state = FlyingAway;
                    Flip = !(characterX > Position.x);
                    Sprite.SetAnimation(new List<F>
                    {
                        new(BaseFrame + 6, 70),
                        new(BaseFrame + 7, 60, PlayFlap),
                        new(BaseFrame + 8, 70),
                        new(BaseFrame + 7, 60)
                    });
                    Sprite.Loop = true;
                }
            }
            switch (state)
            {
                case Pecking:
                    if (!Sprite.Animating)
                    {
                        var animation = new List<F>
                        {
                            new(BaseFrame + 2, 480),
                            new(BaseFrame + 3, 170),
                            new(BaseFrame + 4, 170)
                        };
                        int pecks = env.Random.Next(1, 5);
                        for (int i = 0; i < pecks; i++)
                        {
                            animation.Add(new F(BaseFrame + 3, 70));
                            animation.Add(new F(BaseFrame + 4, 100, PlayPeck));
                        }
                        animation.Add(new F(BaseFrame + 3, 100));
                        animation.Add(new F(BaseFrame + 2, 70));
                        animation.Add(new F(BaseFrame + 1, 70));
                        animation.Add(new F(BaseFrame, 500, DonePecking));
                        Sprite.Loop = false;
                        Sprite.SetAnimation(animation);
                    }
                    break;
                case FlyingAway:
                    Position.x += Flip ? 6f : -6f;
                    YOffset -= 2f + flightOffset;
                    break;
                case Sleeping:
                    if (!Sprite.Animating) Sprite.CurrentFrame = BaseFrame + 5;
                    if (env.Random.NextDouble() < 0.003 && !Sprite.Animating) state = Stopped;
                    break;
                case Stopped:
                    if (env.Random.NextDouble() < 0.008 && !Sprite.Animating && YJumpOffset >= 0f)
                    {
                        switch (env.Random.Next(6))
                        {
                            case 0: state = Sleeping; break;
                            case 1: state = Pecking; break;
                            case 2: Hop(); break;
                            case 3: Flip = !Flip; Hop(); break;
                            default:
                                state = Walking;
                                Sprite.SetAnimation(new List<F> { new(BaseFrame, 100), new(BaseFrame + 1, 100) });
                                Sprite.Loop = true;
                                Flip = !(Position.x >= StartingPosition.x);
                                walkTimer = env.Random.Next(5, 15) * 100;
                                break;
                        }
                    }
                    else if (!Sprite.Animating) Sprite.CurrentFrame = BaseFrame;
                    break;
                case Walking:
                    if (!Flip && !env.IsColliding(BoundingBox(-1, 0))) Position.x -= 1f;
                    else if (Flip && !env.IsColliding(BoundingBox(1, 0))) Position.x += 1f;
                    walkTimer -= ms;
                    if (walkTimer < 0f)
                    {
                        state = Stopped;
                        Sprite.Loop = false;
                        Sprite.StopAnimation();
                        Sprite.CurrentFrame = BaseFrame;
                    }
                    break;
            }
            return base.Update(ms, env);
        }

        // Birdie.draw / drawAboveFrontLayer: over the Front layer only while flying away.
        internal override void Render(CritterWorld env) => DrawCritter(env, state == FlyingAway);
    }

    /// <summary>Crow: lands where it ate a crop (Farm.doSpawnCrow), pecks, hops, sleeps; only farmers within 4 tiles drive it off.</summary>
    internal sealed class Crow : Critter
    {
        private const int Pecking = 0, FlyingAway = 1, Sleeping = 2, Stopped = 3;
        private int state;
        private readonly CritterWorld world;

        internal Crow(CritterWorld world, int tileX, int tileY)
            : base(14, new Vector2(tileX * 64f + 32f, tileY * 64f + 32f))
        {
            this.world = world;
            Flip = world.Random.NextDouble() < 0.5;
        }

        private void Hop() => GravityAffectedDY = -4f;

        private void DonePecking() => state = world.Random.NextDouble() < 0.5 ? Pecking : Stopped;

        private void PlayFlap()
        {
            if (world.IsOnScreen(Position, 64)) GameAudio.Play("batFlap");
        }

        private void PlayPeck()
        {
            if (world.IsOnScreen(Position, 64)) GameAudio.Play("shiny4");
        }

        private void Fly(float ms)
        {
            state = FlyingAway;
            Sprite.SetAnimation(new List<F>
            {
                new(BaseFrame + 6, ms), new(BaseFrame + 7, ms), new(BaseFrame + 8, ms), new(BaseFrame + 9, ms),
                new(BaseFrame + 10, ms, PlayFlap), new(BaseFrame + 7, ms), new(BaseFrame + 9, ms), new(BaseFrame + 8, ms),
                new(BaseFrame + 7, ms)
            });
            Sprite.Loop = true;
        }

        internal override bool Update(float ms, CritterWorld env)
        {
            bool near = env.FarmerWithin(Position / 64f, 4, out float farmerX);
            if (YJumpOffset < 0f && state != FlyingAway)
            {
                if (!Flip && !env.IsColliding(BoundingBox(-2, 0))) Position.x -= 2f;
                else if (!env.IsColliding(BoundingBox(2, 0))) Position.x += 2f;
            }
            if (near && state != FlyingAway)
            {
                if (env.Random.NextDouble() < 0.85) GameAudio.Play("crow");
                Flip = !(farmerX > Position.x);
                Fly(40f);
            }
            switch (state)
            {
                case Pecking:
                    if (Sprite.Animating) break;
                    var animation = new List<F> { new(BaseFrame, 480), new(BaseFrame + 1, 170), new(BaseFrame + 2, 170) };
                    int pecks = env.Random.Next(1, 5);
                    for (int i = 0; i < pecks; i++)
                    {
                        animation.Add(new F(BaseFrame + 3, 70));
                        animation.Add(new F(BaseFrame + 4, 100, PlayPeck));
                    }
                    animation.Add(new F(BaseFrame + 3, 100));
                    animation.Add(new F(BaseFrame + 2, 70));
                    animation.Add(new F(BaseFrame + 1, 70));
                    animation.Add(new F(BaseFrame, 500, DonePecking));
                    Sprite.Loop = false;
                    Sprite.SetAnimation(animation);
                    break;
                case FlyingAway:
                    Position.x += Flip ? 6f : -6f;
                    YOffset -= 2f;
                    break;
                case Sleeping:
                    if (!Sprite.Animating) Sprite.CurrentFrame = BaseFrame + 5;
                    if (env.Random.NextDouble() < 0.003 && !Sprite.Animating) state = Stopped;
                    break;
                case Stopped:
                    if (env.Random.NextDouble() < 0.008 && !Sprite.Animating && YJumpOffset >= 0f)
                    {
                        switch (env.Random.Next(5))
                        {
                            case 0: state = Sleeping; break;
                            case 1: state = Pecking; break;
                            case 2: Hop(); break;
                            case 3: Flip = !Flip; Hop(); break;
                            default: Fly(50f); break;
                        }
                    }
                    else if (!Sprite.Animating) Sprite.CurrentFrame = BaseFrame;
                    break;
            }
            return base.Update(ms, env);
        }

        internal override void Render(CritterWorld env) => DrawCritter(env, false);
    }

    /// <summary>Butterfly: flutters upward in bursts; spring and summer kinds (16x16 frames).</summary>
    internal sealed class Butterfly : Critter
    {
        private float flapTimer, motionMultiplier = 1f;
        private readonly float flapSpeed;
        private Vector2 motion;
        private readonly bool summerButterfly;
        internal bool StayInbounds;
        private readonly CritterWorld world;

        internal Butterfly(CritterWorld world, Vector2 tile)
        {
            this.world = world;
            System.Random random = world.Random;
            Position = tile * 64f;
            StartingPosition = Position;
            if (world.Season == 0)
                BaseFrame = random.NextDouble() < 0.5 ? random.Next(3) * 3 + 160 : random.Next(3) * 3 + 180;
            else
            {
                BaseFrame = random.NextDouble() < 0.5 ? random.Next(3) * 4 + 128 : random.Next(3) * 4 + 148;
                summerButterfly = true;
            }
            motion = new Vector2(
                (float)((random.NextDouble() + 0.25) * 3.0 * (random.NextDouble() < 0.5 ? -1.0 : 1.0) / 2.0),
                (float)((random.NextDouble() + 0.5) * 3.0 * (random.NextDouble() < 0.5 ? -1.0 : 1.0) / 2.0));
            flapSpeed = random.Next(45, 80);
            Sprite = new CritterSprite(BaseFrame, 16, 16) { Loop = false };
            StartingPosition = tile;
        }

        private void DoneWithFlap() => flapTimer = 200 + world.Random.Next(-5, 6);

        internal override bool Update(float ms, CritterWorld env)
        {
            flapTimer -= ms;
            if (flapTimer <= 0f && !Sprite.Animating)
            {
                motionMultiplier = 1f;
                motion.x += env.Random.Next(-80, 81) / 100f;
                motion.y = (float)((env.Random.NextDouble() + 0.25) * -3.0 / 2.0);
                if (Mathf.Abs(motion.x) > 1.5f) motion.x = 3f * Mathf.Sign(motion.x) / 2f;
                if (Mathf.Abs(motion.y) > 3f) motion.y = 3f * Mathf.Sign(motion.y);
                if (StayInbounds)
                {
                    if (Position.x < 128f) motion.x = 0.8f;
                    if (Position.y < 192f) { motion.y /= 2f; flapTimer = 1000f; }
                    if (Position.x > env.MapWidth * 64 - 128) motion.x = -0.8f;
                    if (Position.y > env.MapHeight * 64 - 128) { motion.y = -1f; flapTimer = 100f; }
                }
                float speed = flapSpeed;
                Sprite.SetAnimation(summerButterfly
                    ? new List<F>
                    {
                        new(BaseFrame + 1, speed), new(BaseFrame + 2, speed), new(BaseFrame + 3, speed),
                        new(BaseFrame + 2, speed), new(BaseFrame + 1, speed), new(BaseFrame, speed, DoneWithFlap)
                    }
                    : new List<F>
                    {
                        new(BaseFrame + 1, speed), new(BaseFrame + 2, speed), new(BaseFrame + 1, speed),
                        new(BaseFrame, speed, DoneWithFlap)
                    });
            }
            Position += motion * motionMultiplier;
            motion.y += 0.005f * ms;
            motionMultiplier -= 0.0005f * ms;
            if (motionMultiplier <= 0f) motionMultiplier = 0f;
            return base.Update(ms, env);
        }

        // Butterfly.drawAboveFrontLayer: no shadow.
        internal override void Render(CritterWorld env)
        {
            View.DrawSprite(env, Sprite.Cut(env.Sheet), Position + new Vector2(-64f, YJumpOffset - 128f + YOffset),
                16, 16, 4f, Flip, env.AboveFrontOrder(Position.y), Color.white);
        }
    }

    /// <summary>Seagull: walks, stands, swims on the beach; flies off when someone comes within 4 tiles.</summary>
    internal sealed class Seagull : Critter
    {
        private const int Walking = 0, FlyingAway = 1, Swimming = 2, Stopped = 3;
        private int state;
        private float characterCheckTimer = 200f;
        private bool moveLeft;

        internal Seagull(CritterWorld world, Vector2 position, int startingState) : base(0, position)
        {
            moveLeft = world.Random.NextDouble() < 0.5;
            StartingPosition = position;
            state = startingState;
        }

        private void Hop() => GravityAffectedDY = -4f;

        internal override bool Update(float ms, CritterWorld env)
        {
            characterCheckTimer -= ms;
            if (characterCheckTimer < 0f)
            {
                bool near = env.FarmerOrCharacterWithin(Position / 64f, 4, out float characterX);
                characterCheckTimer = 200f;
                if (near && state != FlyingAway)
                {
                    if (env.Random.NextDouble() < 0.25) GameAudio.Play("seagulls");
                    state = FlyingAway;
                    moveLeft = characterX > Position.x;
                    Sprite.SetAnimation(new List<F>
                    {
                        new(BaseFrame + 10, 80), new(BaseFrame + 11, 80), new(BaseFrame + 12, 80), new(BaseFrame + 13, 100)
                    });
                    Sprite.Loop = true;
                }
            }
            switch (state)
            {
                case Walking:
                    if (moveLeft && !env.IsColliding(BoundingBox(-2, 0))) Position.x -= 2f;
                    else if (!moveLeft && !env.IsColliding(BoundingBox(2, 0))) Position.x += 2f;
                    if (env.Random.NextDouble() < 0.005)
                    {
                        state = Stopped;
                        Sprite.Loop = false;
                        Sprite.StopAnimation();
                        Sprite.CurrentFrame = 0;
                    }
                    break;
                case FlyingAway:
                    Position.x += moveLeft ? -4f : 4f;
                    YOffset -= 2f;
                    break;
                case Swimming:
                    Sprite.CurrentFrame = BaseFrame + 9;
                    float previous = YOffset;
                    YOffset = (env.TotalMilliseconds + (int)Position.x * 4) % 2000.0 < 1000.0 ? 2f : 0f;
                    // The ripple: animations (0, 0) 64x64, 8 frames at 150 ms, fading 0.01 and growing 0.003 a tick.
                    if (YOffset > previous)
                        env.AddEffect(new CritterEffect(CritterWorld.Animation(0, 0, 8), Position,
                            150f, 1, env.Random.NextDouble() < 0.5, 0.01f, 0.003f, true));
                    break;
                case Stopped:
                    if (env.Random.NextDouble() < 0.003 && !Sprite.Animating)
                    {
                        Sprite.Loop = false;
                        switch (env.Random.Next(4))
                        {
                            case 0:
                                var preen = new List<F>
                                {
                                    new(BaseFrame + 2, 100), new(BaseFrame + 3, 100), new(BaseFrame + 4, 200), new(BaseFrame + 5, 200)
                                };
                                int count = env.Random.Next(5);
                                for (int i = 0; i < count; i++)
                                {
                                    preen.Add(new F(BaseFrame + 4, 200));
                                    preen.Add(new F(BaseFrame + 5, 200));
                                }
                                Sprite.SetAnimation(preen);
                                break;
                            case 1:
                                Sprite.SetAnimation(new List<F> { new(6, (short)env.Random.Next(500, 4000)) });
                                break;
                            case 2:
                                var hop = new List<F>
                                {
                                    new(BaseFrame + 6, 500), new(BaseFrame + 7, 100, Hop), new(BaseFrame + 8, 100)
                                };
                                int hops = env.Random.Next(3);
                                for (int i = 0; i < hops; i++)
                                {
                                    hop.Add(new F(BaseFrame + 7, 100));
                                    hop.Add(new F(BaseFrame + 8, 100));
                                }
                                Sprite.SetAnimation(hop);
                                break;
                            default:
                                state = Walking;
                                Sprite.SetAnimation(new List<F> { new(BaseFrame, 200), new(BaseFrame + 1, 200) });
                                Sprite.Loop = true;
                                moveLeft = env.Random.NextDouble() < 0.5;
                                if (env.Random.NextDouble() < 0.33) moveLeft = Position.x > StartingPosition.x;
                                break;
                        }
                    }
                    else if (!Sprite.Animating) Sprite.CurrentFrame = BaseFrame;
                    break;
            }
            Flip = !moveLeft;
            return base.Update(ms, env);
        }

        internal override void Render(CritterWorld env) => DrawCritter(env, false);
    }

    /// <summary>Squirrel: nibbles beside a tree, runs back to it when someone comes within 12 tiles, climbs it and shakes it.</summary>
    internal sealed class Squirrel : Critter
    {
        private float nextNibbleTimer = 1000f, treeRunTimer, characterCheckTimer = 200f;
        private bool running;
        private FarmTree climbed;
        private Vector2Int treeTile;
        private readonly CritterWorld world;

        internal Squirrel(CritterWorld world, Vector2 tile, bool flip)
        {
            this.world = world;
            Position = tile * 64f;
            Flip = flip;
            BaseFrame = 60;
            Sprite = new CritterSprite(BaseFrame, 32, 32) { Loop = false };
            StartingPosition = tile;
        }

        private void DoneNibbling() => nextNibbleTimer = world.Random.Next(2000);

        internal override bool Update(float ms, CritterWorld env)
        {
            nextNibbleTimer -= ms;
            if (!Sprite.Animating && nextNibbleTimer <= 0f)
            {
                int nibbles = env.Random.Next(2, 8);
                var animation = new List<F>();
                for (int i = 0; i < nibbles; i++)
                {
                    animation.Add(new F(BaseFrame, 200));
                    animation.Add(new F(BaseFrame + 1, 200));
                }
                animation.Add(new F(BaseFrame, 200, DoneNibbling));
                Sprite.SetAnimation(animation);
            }
            characterCheckTimer -= ms;
            if (characterCheckTimer <= 0f && !running)
            {
                if (env.FarmerOrCharacterWithin(Position / 64f, 12, out _))
                {
                    running = true;
                    Sprite.SetAnimation(new List<F>
                    {
                        new(BaseFrame + 2, 50), new(BaseFrame + 3, 50), new(BaseFrame + 4, 50),
                        new(BaseFrame + 5, 120), new(BaseFrame + 6, 80), new(BaseFrame + 7, 50)
                    });
                    Sprite.Loop = true;
                }
                characterCheckTimer = 200f;
            }
            if (running)
            {
                if (treeRunTimer > 0f) Position.y -= 4f;
                else Position.x += Flip ? -4f : 4f;
            }
            if (running && characterCheckTimer <= 0f && treeRunTimer <= 0f)
            {
                characterCheckTimer = 100f;
                var key = new Vector2Int((int)(Position.x / 64f), (int)Position.y / 64);
                FarmTree tree = env.TreeAt(key);
                if (tree != null)
                {
                    treeRunTimer = 700f;
                    climbed = tree;
                    treeTile = key;
                    Position = new Vector2(key.x, key.y) * 64f;
                    return false;
                }
            }
            if (treeRunTimer > 0f)
            {
                treeRunTimer -= ms;
                if (treeRunTimer <= 0f)
                {
                    // Tree.performUseAction -> Tree.shake: the tree rustles and sways, leaves fall, maybe
                    // butterflies, and the seed it has today drops (decided by the server).
                    if (climbed != null && climbed.IsMature)
                    {
                        GameAudio.Play("leafrustle");
                        climbed.ShakeFromUse();
                        env.ShakeTreeButterflies(treeTile);
                        env.ShakeTreeSeed(climbed, treeTile);
                    }
                    return true;
                }
            }
            return base.Update(ms, env);
        }

        /// <summary>Squirrel.draw: centred on its position; while climbing, turned a quarter toward the trunk.</summary>
        internal override void Render(CritterWorld env)
        {
            bool climbing = treeRunTimer > 0f;
            Vector2 draw = Position + new Vector2((climbing ? (Flip ? 224f : -16f) : 0f) - 64f,
                YJumpOffset - 64f + YOffset + (climbing ? (Flip ? 0f : 128f) : 0f));
            float rotation = climbing ? (Flip ? 1f : -1f) * Mathf.PI / 2f : 0f;
            int order = env.Order(Position.y + 64f + (climbing ? 128f : 0f) + Position.x / 100f);
            View.DrawSprite(env, Sprite.Cut(env.Sheet), draw, 32, 32, 4f, Flip, order, Color.white, rotation);
            if (climbing) View.HideShadow();
            else View.DrawShadow(env, Position + new Vector2(0f, 60f),
                3f + Mathf.Max(-3f, (YJumpOffset + YOffset) / 16f), env.Order(Position.y - 1f) - 1);
        }
    }

    /// <summary>Rabbit: sits beside a bush and dashes into it as soon as it comes on screen.</summary>
    internal sealed class Rabbit : Critter
    {
        private float characterCheckTimer = 200f;
        private bool running;

        internal Rabbit(CritterWorld world, Vector2 tile, bool flip)
        {
            Position = tile * 64f;
            Flip = flip;
            bool winter = world.Season == 3;
            BaseFrame = winter ? 74 : 54;
            Sprite = new CritterSprite(winter ? 69 : 68, 32, 32) { Loop = true };
            StartingPosition = tile;
        }

        internal override bool Update(float ms, CritterWorld env)
        {
            characterCheckTimer -= ms;
            if (characterCheckTimer <= 0f && !running)
            {
                if (env.IsOnScreen(Position, -32))
                {
                    running = true;
                    Sprite.SetAnimation(new List<F>
                    {
                        new(BaseFrame, 40), new(BaseFrame + 1, 40), new(BaseFrame + 2, 40),
                        new(BaseFrame + 3, 100), new(BaseFrame + 5, 70), new(BaseFrame + 5, 40)
                    });
                    Sprite.Loop = true;
                }
                characterCheckTimer = 200f;
            }
            if (running) Position.x += Flip ? -6f : 6f;
            if (running && characterCheckTimer <= 0f)
            {
                characterCheckTimer = 200f;
                var lane = new Rect(Position.x + 32f, Position.y - 32f, 4f, 192f);
                FarmBush bush = env.BushTouching(lane);
                if (bush != null)
                {
                    // Bush.performUseAction -> Bush.shake: the bush sways as the rabbit dives in, and a
                    // berry bush in season drops its berries on the ground (decided by the server).
                    bush.Shake(Flip);
                    DailyEventPlayer.Active?.CritterShookBush(bush);
                    return true;
                }
            }
            return base.Update(ms, env);
        }

        internal override void Render(CritterWorld env) => DrawCritter(env, false);
    }

    /// <summary>Firefly: a glowing pixel drifting at random, with its own light.</summary>
    internal sealed class Firefly : Critter
    {
        private Vector2 motion;
        private WorldLightSource light;

        internal Firefly(CritterWorld world, Vector2 tile)
        {
            BaseFrame = -1;
            Position = tile * 64f;
            StartingPosition = tile * 64f;
            motion = new Vector2(world.Random.Next(-10, 11) * 0.1f, world.Random.Next(-10, 11) * 0.1f);
            LightRadius = world.Random.Next(4, 6) * 0.1f;
        }

        /// <summary>LightSource(4, position, radius 0.4-0.5, Color.Purple * 0.8): the sconce mask, 512 pixels at scale 1.</summary>
        private float LightRadius { get; }

        internal override bool Update(float ms, CritterWorld env)
        {
            Position += motion;
            motion.x += env.Random.Next(-1, 2) * 0.1f;
            motion.y += env.Random.Next(-1, 2) * 0.1f;
            motion.x = Mathf.Clamp(motion.x, -1f, 1f);
            motion.y = Mathf.Clamp(motion.y, -1f, 1f);
            return env.IsOffMap(Position);
        }

        internal override void Render(CritterWorld env)
        {
            View.DrawSprite(env, CritterWorld.WhitePixel, Position, 4, 4, 1f, false, env.AboveFrontOrder(Position.y), Color.white);
            if (light == null)
                light = WorldLightSource.Create(View.Root.transform, "Firefly Light", 4, LightRadius,
                    new Color(128f / 255f, 0f, 128f / 255f, 1f) * 0.8f, Vector3.zero);
            light.transform.position = env.ToWorld(Position);
        }
    }

    /// <summary>Frog: a water leaper sitting on the bank (leaps into the water when someone comes within 6 tiles) or a jumper from cut weeds.</summary>
    internal sealed class Frog : Critter
    {
        private readonly bool waterLeaper;
        private bool leapingIntoWater, splash;
        private float characterCheckTimer = 200f, beforeFadeTimer, alpha = 1f;

        internal Frog(CritterWorld world, Vector2 tile, bool waterLeaper = false, bool forceFlip = false)
        {
            this.waterLeaper = waterLeaper;
            Position = tile * 64f;
            Sprite = new CritterSprite(waterLeaper ? 300 : 280, 16, 16) { Loop = true };
            if (!Flip & forceFlip) Flip = true;
            if (waterLeaper)
                Sprite.SetAnimation(new List<F>
                {
                    new(300, 600), new(304, 100), new(305, 100), new(306, 300), new(305, 100), new(304, 100)
                });
            else
            {
                Sprite.SetAnimation(new List<F> { new(280, 60), new(281, 70), new(282, 140), new(283, 90) });
                beforeFadeTimer = 1000f;
                Flip = Position.x + 4f < world.LocalFarmerPixels.x;
            }
            StartingPosition = tile;
        }

        private void StartSplash() => splash = true;

        private void Leap()
        {
            Sprite.SetAnimation(new List<F>
            {
                new(300, 100), new(301, 100), new(302, 100), new(303, 1500, StartSplash, true)
            });
            Sprite.Loop = false;
            Sprite.OldFrame = 303;
            GravityAffectedDY = -6f;
        }

        internal override bool Update(float ms, CritterWorld env)
        {
            if (waterLeaper)
            {
                if (!leapingIntoWater)
                {
                    characterCheckTimer -= ms;
                    if (characterCheckTimer <= 0f)
                    {
                        if (env.FarmerOrCharacterWithin(Position / 64f, 6, out _))
                        {
                            leapingIntoWater = true;
                            Leap();
                        }
                        else if (env.Random.NextDouble() < 0.01) GameAudio.Play("croak");
                        characterCheckTimer = 200f;
                    }
                }
                else
                {
                    Position.x += Flip ? -4f : 4f;
                    if (GravityAffectedDY >= 0f && YJumpOffset >= 0f)
                    {
                        Leap();
                        YJumpOffset = 0f;
                        if (env.IsWater((int)Position.x / 64, (int)Position.y / 64)) splash = true;
                    }
                }
            }
            else
            {
                Position.x += Flip ? -3f : 3f;
                beforeFadeTimer -= ms;
                if (beforeFadeTimer <= 0f)
                {
                    alpha -= 0.001f * ms;
                    if (alpha <= 0f) return true;
                }
                if (env.IsWater((int)Position.x / 64, (int)Position.y / 64)) splash = true;
            }
            if (!splash) return base.Update(ms, env);
            env.Splash(Position);
            return true;
        }

        internal override void Render(CritterWorld env)
        {
            Color color = new(1f, 1f, 1f, alpha);
            View.DrawSprite(env, Sprite.Cut(env.Sheet), Position + new Vector2(0f, YJumpOffset - 20f + YOffset),
                16, 16, 4f, Flip, env.Order(Position.y + 64f), color);
            View.DrawShadow(env, Position + new Vector2(32f, 40f), 3f + Mathf.Max(-3f, (YJumpOffset + YOffset) / 16f),
                env.Order(Position.y - 1f) - 1, alpha);
        }
    }

    /// <summary>Woodpecker: pecks at a trunk; flies off when someone comes within 6 tiles or the tree becomes a stump.</summary>
    internal sealed class Woodpecker : Critter
    {
        private bool flyingAway;
        private readonly FarmTree tree;
        private float peckTimer, characterCheckTimer = 200f;
        private readonly CritterWorld world;

        internal Woodpecker(CritterWorld world, FarmTree tree, Vector2 tile)
        {
            this.world = world;
            this.tree = tree;
            Position = tile * 64f + new Vector2(32f, 0f);
            StartingPosition = tile * 64f;
            BaseFrame = 320;
            Sprite = new CritterSprite(320, 16, 16);
        }

        private void DonePecking() => peckTimer = world.Random.Next(1000, 3000);

        private void PlayFlap()
        {
            if (world.IsOnScreen(Position, 64)) GameAudio.Play("batFlap");
        }

        private void PlayPeck()
        {
            if (world.IsOnScreen(Position, 64)) GameAudio.Play("Cowboy_gunshot");
        }

        internal override bool Update(float ms, CritterWorld env)
        {
            if (Sprite == null || tree == null) return true;
            if (YJumpOffset < 0f && !flyingAway)
            {
                if (!Flip && !env.IsColliding(BoundingBox(-2, 0))) Position.x -= 2f;
                else if (!env.IsColliding(BoundingBox(2, 0))) Position.x += 2f;
            }
            peckTimer -= ms;
            if (!flyingAway && peckTimer <= 0f && !Sprite.Animating)
            {
                int pecks = env.Random.Next(2, 8);
                var animation = new List<F>();
                for (int i = 0; i < pecks; i++)
                {
                    animation.Add(new F(BaseFrame, 100));
                    animation.Add(new F(BaseFrame + 1, 100, PlayPeck));
                }
                animation.Add(new F(BaseFrame, 200, DonePecking));
                Sprite.SetAnimation(animation);
                Sprite.Loop = false;
            }
            characterCheckTimer -= ms;
            if (characterCheckTimer < 0f)
            {
                bool near = env.FarmerOrCharacterWithin(Position / 64f, 6, out float characterX);
                characterCheckTimer = 200f;
                if ((near || tree.IsStump) && !flyingAway)
                {
                    flyingAway = true;
                    Flip = !(near && characterX > Position.x);
                    Sprite.SetAnimation(new List<F>
                    {
                        new(BaseFrame + 2, 70), new(BaseFrame + 3, 60, PlayFlap), new(BaseFrame + 4, 70), new(BaseFrame + 3, 60)
                    });
                    Sprite.Loop = true;
                }
            }
            if (flyingAway)
            {
                Position.x += Flip ? 6f : -6f;
                YOffset -= 1f;
            }
            return base.Update(ms, env);
        }

        // Woodpecker.drawAboveFrontLayer (layer 1): on the trunk's side; the shadow in the world layer.
        internal override void Render(CritterWorld env)
        {
            View.DrawSprite(env, Sprite.Cut(env.Sheet), Position + new Vector2(-80f, YJumpOffset - 64f + YOffset),
                16, 16, 4f, Flip, env.AboveFrontOrder(env.MapHeight * 64f), Color.white);
            View.DrawShadow(env, Position + new Vector2(0f, -4f), 3f + Mathf.Max(-3f, (YJumpOffset + YOffset) / 16f),
                env.Order(Position.y - 1f) - 1);
        }
    }

    /// <summary>Owl: crosses the night sky, drawn MediumBlue over everything, moving against the view a little.</summary>
    internal sealed class Owl : Critter
    {
        internal Owl(Vector2 position)
        {
            BaseFrame = 83;
            Position = position;
            Sprite = new CritterSprite(BaseFrame, 32, 32);
            StartingPosition = position;
            Sprite.SetAnimation(new List<F> { new(83, 100), new(84, 100), new(85, 100), new(86, 100) });
        }

        internal override bool Update(float ms, CritterWorld env)
        {
            Vector2 parallax = env.ViewportDelta * 0.15f;
            Position.y += ms * 0.2f;
            Position.x += ms * 0.05f;
            Position -= parallax;
            return base.Update(ms, env);
        }

        internal override void Render(CritterWorld env)
        {
            View.DrawSprite(env, Sprite.Cut(env.Sheet), Position + new Vector2(-64f, YJumpOffset - 128f + YOffset),
                32, 32, 4f, Flip, env.AboveFrontOrder(Position.y), new Color(0f, 0f, 205f / 255f));
        }
    }

    /// <summary>Cloud: a summer cloud shadow (Cursors 128,0,146,99 at zoom 4-6) drifting up and to the left.</summary>
    internal sealed class Cloud : Critter
    {
        internal const int Width = 147, Height = 100;
        internal readonly int Zoom;
        private readonly bool verticalFlip, horizontalFlip;

        internal Cloud(CritterWorld world, Vector2 tile)
        {
            Position = tile * 64f;
            StartingPosition = tile;
            verticalFlip = world.Random.NextDouble() < 0.5;
            horizontalFlip = world.Random.NextDouble() < 0.5;
            Zoom = world.Random.Next(4, 7);
        }

        internal override bool Update(float ms, CritterWorld env)
        {
            Position.y -= ms * 0.02f;
            Position.x -= ms * 0.02f;
            return Position.x < -Width * Zoom || Position.y < -Height * Zoom;
        }

        internal override Rect BoundingBox(int xOffset, int yOffset) => new(Position.x, Position.y, Width * Zoom, Height * Zoom);

        internal override void Render(CritterWorld env)
        {
            Texture2D cursors = StardewUiAtlas.Cursors;
            Sprite sprite = cursors != null ? AtlasSprites.FromTop(cursors, 128, 0, 146, 99, new Vector2(0.5f, 0.5f)) : null;
            bool both = verticalFlip && horizontalFlip;
            // Both flips draw it turned half a turn about its corner; otherwise one mirror at most.
            View.DrawSprite(env, sprite, Position, 146, 99, Zoom, !both && horizontalFlip, CritterWorld.CloudOrder,
                Color.white, both ? Mathf.PI : 0f, !both && verticalFlip);
        }
    }

    /// <summary>CrabCritter: a crab shuffling along a strip of sand, skittering away and diving when someone comes within 7 tiles.</summary>
    internal sealed class CrabCritter : Critter
    {
        private Rect movementBounds;
        private float nextCharacterCheck = 2f, nextFrameChange, nextMovementChange, skitterTime = 5f;
        private bool moving, diving, skittering;
        private int currentFrame, crabVariant = 1;
        private Vector2 movementDirection;

        internal CrabCritter(Vector2 startPosition)
        {
            Position = startPosition;
            movementBounds = new Rect(startPosition.x - 128f, startPosition.y, 256f, 0f);
        }

        internal override bool Update(float ms, CritterWorld env)
        {
            float seconds = ms / 1000f;
            nextFrameChange -= seconds;
            if (skittering) skitterTime -= seconds;
            if (nextFrameChange <= 0f && (moving || skittering))
            {
                if (++currentFrame >= 4) currentFrame = 0;
                nextFrameChange = skittering ? env.RandomFloat(0.025f, 0.05f) : env.RandomFloat(0.05f, 0.15f);
            }
            if (skittering)
            {
                if (YJumpOffset >= 0f)
                {
                    if (!diving) GravityAffectedDY = env.Random.Next(0, 4) == 0 ? -4f : -2f;
                    else
                    {
                        if (env.IsWater((int)Position.x / 64, (int)Position.y / 64))
                        {
                            env.Splash(Position);
                            return true;
                        }
                        GravityAffectedDY = -4f;
                    }
                }
            }
            else
            {
                nextCharacterCheck -= seconds;
                if (nextCharacterCheck <= 0f)
                {
                    if (env.FarmerOrCharacterWithin(Position / 64f, 7, out float characterX))
                    {
                        crabVariant = 0;
                        skittering = true;
                        movementDirection.x = characterX <= Position.x ? 3f : -3f;
                    }
                    nextCharacterCheck = 0.25f;
                }
                if (!skittering)
                {
                    if (moving && YJumpOffset >= 0f) GravityAffectedDY = -1f;
                    nextMovementChange -= seconds;
                    if (nextMovementChange <= 0f)
                    {
                        moving = !moving;
                        movementDirection = moving ? new Vector2(env.Random.NextDouble() <= 0.5 ? -1f : 1f, 0f) : Vector2.zero;
                        nextMovementChange = moving ? env.RandomFloat(0.15f, 0.5f) : env.RandomFloat(0.2f, 1f);
                    }
                }
            }
            Position += movementDirection;
            if (!diving && !env.IsPassable((int)(Position.x / 64f), (int)(Position.y / 64f)))
            {
                Position -= movementDirection;
                movementDirection *= -1f;
            }
            if (!skittering)
            {
                if (Position.x < movementBounds.xMin) { Position.x = movementBounds.xMin; movementDirection *= -1f; }
                if (Position.x > movementBounds.xMax) { Position.x = movementBounds.xMax; movementDirection *= -1f; }
            }
            else if (!diving && env.IsWater((int)(Position.x / 64f + Mathf.Sign(movementDirection.x)), (int)Position.y / 64))
            {
                if (YJumpOffset >= 0f) GravityAffectedDY = -7f;
                diving = true;
            }
            return skitterTime <= 0f || base.Update(ms, env);
        }

        internal override void Render(CritterWorld env)
        {
            float alpha = Mathf.Clamp01(skitterTime);
            int frame = currentFrame == 3 ? 1 : currentFrame;
            Sprite sprite = env.Sheet != null
                ? AtlasSprites.FromTop(env.Sheet, frame * 18, 272 + crabVariant * 18, 18, 18, new Vector2(0.5f, 0.5f))
                : null;
            View.DrawSprite(env, sprite, Position + new Vector2(0f, YJumpOffset - 20f + YOffset), 18, 18, 4f, Flip,
                env.Order(Position.y + 32f), new Color(1f, 1f, 1f, alpha));
            View.DrawShadow(env, Position + new Vector2(32f, 40f), 3f + Mathf.Max(-3f, (YJumpOffset + YOffset) / 16f),
                env.Order(Position.y - 1f) - 1, alpha);
        }
    }
}
