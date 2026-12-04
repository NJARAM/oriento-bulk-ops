namespace Oriento.Api.Domain;

public enum TicketDirection { In, Out }

public enum TicketStatus { Pending, Confirmed, Rejected }

public enum MovementKind { Receipt, Bagging, Rebagging, Dispatch }

public enum InvoiceKind { Advance, Final, CreditNote, Storage, Reimbursement }

public enum AdvanceBasis { Manifest, Discharged }

public enum JournalSide { Dr, Cr }

public enum BaggingShift { Day, Night }

public enum UserRole
{
    Admin,
    OperationsManager,
    DocumentationOfficer,
    StoresClerk,
    DispatchClerk,
    Supervisor,
    FinanceOfficer,
    /// <summary>External client user: sees only the portal for their own client.</summary>
    Client
}
