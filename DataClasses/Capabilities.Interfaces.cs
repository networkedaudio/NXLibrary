namespace ArcadiaAPI.DataClasses
{
	internal class Capabilities
	{
		public class Interfaces
		{
			public Interfaces(string json)
			{

			}

			public string type { get; set; }
			public bool fec { get; set; }
			public bool networkQuality { get; set; }
			public bool power { get; set; }
			public bool mode { get; set; }
			public bool termination { get; set; }
			public bool callSignal { get; set; }
			public bool? portFunction { get; set; }
			public bool? baudRate { get; set; }
		}

	}
}
