namespace eFinanzer.Common.Models;

public enum ReceiptType
{
    Standard,
    
    /// <summary>
    /// Haushaltsrate
    /// </summary>
    BudgetInstallment,
    
    /// <summary>
    /// Carrayover at the start of a fiscal year
    /// </summary>
    Carryover
}