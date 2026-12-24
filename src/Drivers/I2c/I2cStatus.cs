namespace GlieseOS.Drivers.I2c;

/// <summary>How a transfer on an I2C bus ended.</summary>
internal enum I2cStatus
{
    /// <summary>Every byte went through and was acknowledged.</summary>
    Done,

    /// <summary>Nothing answered at the address, or the device refused a byte.</summary>
    NoAcknowledge,

    /// <summary>A start or a stop the controller did not send was seen on the bus.</summary>
    BusError,

    /// <summary>The controller lost the bus: a line it released did not go up.</summary>
    ArbitrationLost,

    /// <summary>The controller did not finish in time.</summary>
    Timeout,

    /// <summary>The controller refused the command, or ended it short.</summary>
    ControllerError,
}
