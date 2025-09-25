using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.ServiceModel;

namespace Common
{
	[DataContract] //DataContract za slozene tipove podataka koji se serijalizuju
    public class EegMeta
	{
		[DataMember]
		public string ParticipantId { get; set; }

		[DataMember]
		public string FileName { get; set; }

		[DataMember]
		public int TotalRows { get; set; }

		[DataMember]
		public string SchemaVersion { get; set; }

		[DataMember]
		public DateTime StartedAt { get; set; }
	}

	[DataContract]
	public class Ack
	{
		[DataMember]
		public bool Success { get; set; }

		[DataMember]
		public string Message { get; set; }

		[DataMember]
		public string Status { get; set; }
	}

	[DataContract]
	[KnownType(typeof(DataFormatFault))]
	[KnownType(typeof(ValidationFault))]
	public class EegServiceFault
	{
		[DataMember]
		public string Message { get; set; }

		[DataMember]
		public string FaultType { get; set; }

		[DataMember]
		public DateTime Timestamp { get; set; }
	}

	[DataContract]
	public class DataFormatFault : EegServiceFault
	{
		[DataMember]
		public string FieldName { get; set; }

		[DataMember]
		public string InvalidValue { get; set; }
	}

	[DataContract]
	public class ValidationFault : EegServiceFault
	{
		[DataMember]
		public string ValidationRule { get; set; }

		[DataMember]
		public double ExpectedMin { get; set; }

		[DataMember]
		public double ExpectedMax { get; set; }

		[DataMember]
		public double ActualValue { get; set; }
	}

	[ServiceContract]
	public interface IEegService
	{
		[OperationContract]
		[FaultContract(typeof(DataFormatFault))]
		[FaultContract(typeof(ValidationFault))]
		Ack StartSession(EegMeta meta);

		[OperationContract]
		[FaultContract(typeof(DataFormatFault))]
		[FaultContract(typeof(ValidationFault))]
		Ack PushSample(EegSample sample);

		[OperationContract]
		[FaultContract(typeof(DataFormatFault))]
		[FaultContract(typeof(ValidationFault))]
		Ack EndSession();
	}
}


