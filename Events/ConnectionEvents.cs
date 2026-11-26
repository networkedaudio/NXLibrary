using ArcadiaAPI.DataClasses;

namespace ArcadiaAPI.Events
{
   

    public class ConnectionEvents
    {
        public event EventHandler<ConnectionEventArgs> ChannelsChanged;
        public event EventHandler<ConnectionLabelArgs> LabelChanged;


        public virtual void OnChannelsChanged(ConnectionEventArgs eventArgs)
        {
            ChannelsChanged?.Invoke(this, eventArgs);
        }

        public virtual void OnLabelChanged(ConnectionLabelArgs eventArgs)
        {
            LabelChanged?.Invoke(this, eventArgs);
        }
    }


}
