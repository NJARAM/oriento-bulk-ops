namespace Oriento.Api.Domain;

/// <summary>A master-data row people pick from a list. Rows in use are deactivated, never deleted.</summary>
public interface IMasterData
{
    int Id { get; set; }
    string Name { get; set; }
    bool IsActive { get; set; }
}

public class Client : IMasterData
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Short code for reports and account names, e.g. "CLA".</summary>
    public string? Code { get; set; }
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? TaxNumber { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Product : IMasterData
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Vessel : IMasterData
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? ImoNumber { get; set; }
    public bool IsActive { get; set; } = true;
}

public class CostCategory : IMasterData
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

/// <summary>Bag size used in bagging and dispatch, e.g. 25 kg, 50 kg, 1 tonne.</summary>
public class BagSize : IMasterData
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Kg { get; set; }
    public bool IsActive { get; set; } = true;

    public decimal Mt => Kg / 1000m;
}

public class DocumentType : IMasterData
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

/// <summary>Port charge type (port handling, wharfage, agency fees…) picked on each reimbursable cost line.</summary>
public class PortCharge : IMasterData
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
