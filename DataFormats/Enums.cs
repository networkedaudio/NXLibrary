using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ArcadiaAPI.DataFormats
{
    public class Enums
    {
        public enum InputOutput
        {
            Input,
            Output
        }
        public enum KeyDestinationType
        {
            None = 0,
            Port = 06,
            Channel = 20,
            Role = 88
        }

        public enum EntityType
        {
            Partyline = 0,
            Port = 1,
            Role = 3
        }

        public enum KeyIndex
        {
            A = 0,
            B = 1,
            C = 2,
            D = 3,
            REPLY = 4
        }

        public enum ChannelModify
        {
            join,
            leave
        }

        public enum DeviceType
        {
            FSII_BP
        }

        public enum TalkTypes
        {
            talk,
            listen,
            talklisten,
            forcelisten,
            talkforcelisten,
            forcetalkforcelisten

        }

        public enum TalkButtonMode
        {
            latching,
            disabled
        }
    }
}
