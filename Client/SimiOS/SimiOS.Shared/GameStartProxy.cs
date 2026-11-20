using FSO.Client;
using FSO.LotView;
using FSO.UI;
using SimiOS.Client;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimiOS.Windows
{
    public class GameStartProxy
    {
        public void Start(bool useDX)
        {
            GameFacade.DirectX = useDX;
            World.DirectX = useDX;
            SimiOSGame game = new SimiOSGame();

            game.Run();
            game.Dispose();
        }
    }
}
