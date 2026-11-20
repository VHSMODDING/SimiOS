using FSO.Client;
using FSO.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;

namespace SimiOS.Client.Utils
{
    /// <summary>The clean, genuinely transparent "The SimiOS" logo used by every front-end screen.</summary>
    public static class SimiOSLogo
    {
        private static Texture2D Clean;

        public static Texture2D Get(bool stacked)
        {
            if (Clean != null && !Clean.IsDisposed) return Clean;
            Clean = Content.Get().CustomUI.Get("logo_simios_clean.png").Get(GameFacade.GraphicsDevice);
            return Clean;
        }
    }
}
