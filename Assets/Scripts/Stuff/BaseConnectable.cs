using Assets.Scripts.Bases;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Assets.Scripts.Stuff
{
    public class BaseConnectable : ConnectableLabel
    {
        public override ConnectableType Type => ConnectableType.InsideBase;

        public Placeable Placeable { get; private set; }
        public Base Base { get; private set; }

        public void Init(Placeable placeable, Base @base)
        {
            Placeable = placeable;
            Base = @base;
        }

        public override void Disconnect()
        {
            Base.Disconnect(this);
            Placeable = null;
            Base = null;
            Game.Instance.ConnectablePool.Store(this, Game.Instance.PrefabsStore.BaseConnectable);
        }
    }
}
