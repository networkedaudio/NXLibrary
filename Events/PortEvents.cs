using ArcadiaAPI.DataClasses;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ArcadiaAPI.Events
{
   

    public class PortEvents
    {
        public event EventHandler<LevelEventArgs> LevelChanged;



        public virtual void OnLevelChanged(LevelEventArgs eventArgs)
        {
            LevelChanged?.Invoke(this, eventArgs);
        }


    }


}
