using ArcadiaAPI.DataClasses;

namespace ArcadiaAPI.Events
{
   

    public class KeysetEvents
    {
        public event EventHandler<KeysetEventArgs> ReplyKeyChanged;



        public virtual void OnReplyKeyChanged(KeysetEventArgs eventArgs)
        {
            ReplyKeyChanged?.Invoke(this, eventArgs);
        }


    }


}
