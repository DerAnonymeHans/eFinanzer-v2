using eFinanzer.Common.Database.Models;

namespace eFinanzer.Common.Models;

public enum ReceiptPositionState
{
    /// <summary>
    /// The position is only planned. No money has flown
    /// </summary>
    Planned,
    /// <summary>
    /// The position was already bough by someone, but no money of the accounting unit has flown.
    /// </summary>
    Payable,
    /// <summary>
    /// The accounting units money has flown.
    /// </summary>
    Completed
}