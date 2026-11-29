namespace Doppelganger.Isolation.Target;

/// <summary>
/// Code under test that calls generic methods: the instantiations are made here, not in the test.
/// </summary>
public class TemplatePublisher(TemplateStore store, TaxTable taxes)
{
    public bool Publish(string name) => store.Save(new CustomTemplate(name));

    public int Pending() => store.Count<Template>() + store.Count<CustomTemplate>();

    public decimal Tax(int code) => taxes.Lookup(code);

    public decimal Rate(string text) => ExchangeRates.Parse<decimal>(text);

    public bool Announce(string name) => ExchangeRates.Publish(new CustomTemplate(name));

    public int Retries() => AppSettings.Read<int>("retries");
}
