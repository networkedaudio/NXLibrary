using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ArcadiaAPI.DataClasses
{
    internal class Licenses
    {
        // Root myDeserializedClass = JsonConvert.DeserializeObject<List<Root>>(myJsonResponse);
        public class LicensedPort
        {
            public int id { get; set; }
            public string ownerGid { get; set; }
        }

            public bool licenseFound { get; set; }
            public bool panelLicensed { get; set; }
            public bool wirelessBeltpackLicensed { get; set; }
            public bool rebootRequiredToActivate { get; set; }
            public string excessLicensedItem { get; set; }
            public List<LicensedPort> licensedPorts { get; set; }
            public bool helixnetLicensed { get; set; }
            public bool lqLicensed { get; set; }
        }

}
