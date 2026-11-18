using Microsoft.Xna.Framework;

namespace FSO.Common.Rendering.Framework
{
    public abstract class Game : Microsoft.Xna.Framework.Game
    {
        protected GraphicsDeviceManager Graphics;
        protected GameScreen Screen;

		public Game() : base()
        {
            Graphics = new GraphicsDeviceManager(this);
            // FreeSO's 2D world projection (the -1.5/-0.5 offsets in
            // _2DWorldBatch.ResetMatrices) was written for the older MonoGame
            // OpenGL backend, which always applied the D3D9-style half-pixel
            // fix-up. MonoGame 3.8 disables it by default, so every screen
            // pixel centre then lands exactly on a texel edge. Point sampling
            // at an exact edge is ambiguous: on Apple GPUs some sprites round
            // one way and some the other, shifting multi-tile objects (piano,
            // cars, stairs...) by one pixel against each other. Restore the
            // behaviour the renderer was designed for.
            if (!FSOEnvironment.DirectX) Graphics.PreferHalfPixelOffset = true;
        }

        protected override void Initialize(){
            base.Initialize();

            Screen = new GameScreen(GraphicsDevice);
        }

        protected override void Update(GameTime gameTime){
            Screen.Update(gameTime, IsActive);
        }

        protected override void Draw(GameTime gameTime){
            base.Draw(gameTime);
            Screen.Draw(gameTime);
        }
    }
}
