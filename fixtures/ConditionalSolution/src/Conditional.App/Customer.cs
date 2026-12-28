namespace Conditional.App;

public class Customer
{
    public string Name { get; set; } = string.Empty;
}

public record Ticket(int Number, string Code);

public class Invoice
{
    public string Name { get; set; } = string.Empty;

    public string Label(Customer customer) => customer.Name;
#if !DEBUG
    public string Printed(Customer customer) => $"for {customer.Name}";
    public int Numbered(Ticket ticket) => ticket.Number;
#endif
}

public partial class Vault
{
    public int Open() => Secret();

    private int Secret() => 1;
}
