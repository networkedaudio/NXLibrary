using ArcadiaAPI.DataClasses;

namespace ArcadiaAPI.Events
{
   

    public class AlertEvents
    {
        public event EventHandler<AlertEventArgs> AlertReceived;


        //if ProcessCompleted is not null then call delegate
        public virtual void OnAlertReceived(AlertEventArgs eventArgs)
        {
            AlertReceived?.Invoke(this, eventArgs);
        }
    }

}
