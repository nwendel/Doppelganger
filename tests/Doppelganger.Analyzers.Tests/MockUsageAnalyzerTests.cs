namespace Doppelganger.Analyzers.Tests;

public class MockUsageAnalyzerTests
{
    [Theory]
    [InlineData("mock.Setup(b => b.Add(1, 2).Returns(3));")]
    [InlineData("mock.Setup(b => b.Add(1, It.IsAny<int>()).ReturnsUsing((a, b) => a + b));")]
    [InlineData("mock.Setup(b => b.Add(It.Is<int>(a => a > 1), Doppelganger.It.IsAny<int>()).Throws(new Exception()));")]
    [InlineData("mock.Setup(b => b.TryParse(It.IsAny<string>(), out It.Out(5)).Returns(true));")]
    [InlineData("mock.Setup(b => b.TryParse(It.IsAny<string>(), out _).ReturnsUsing((string text, out int value) => int.TryParse(text, out value)));")]
    [InlineData("mock.Setup(b => b.Dispose(It.Is<IDisposable>(calculator as IDisposable)));")]
    [InlineData("mock.Setup(b => b.Dispose(calculator as IDisposable));")]
    [InlineData("var total = 5; mock.Setup(b => b.Accumulate(ref total, 1).Returns(true));")]
    [InlineData("mock.Setup(b => b.Name.Returns(\"a\"));")]
    [InlineData("mock.Setup(b => b.Name.Set(It.IsAny<string>()));")]
    [InlineData("mock.Setup(b => b.Indexer(It.IsAny<int>()).Returns(1));")]
    [InlineData("mock.Setup(b => b.Indexer(1).Set(2).Callback((key, value) => { }));")]
    [InlineData("mock.Setup(b => b.Accumulate(ref It.Ref(5), 1).Returns(true));")]
    [InlineData("mock.Setup(b => b.Indexer(1).Set(It.IsAny<int>()));")]
    [InlineData("mock.Verify(c => c.Indexer(It.IsAny<int>()).Set(It.Is<int>(v => v > 0)), Times.Once);")]
    [InlineData("mock.Setup(b => b.Indexer(It.IsAny<int>()).Callback(i => { }).Returns(1));")]
    [InlineData("mock.Setup(b => b.Name.Set(It.Is<string>(n => n.Length > 0)).ThrowsUsing(n => new Exception(n)));")]
    [InlineData("mock.Setup(b => b.Add(It.IsAny<int>(), 1).Callback((a, b) => { }).ThrowsUsing((a, b) => new Exception()));")]
    [InlineData("mock.Setup(b => b.Clear());")]
    [InlineData("mock.Verify(c => c.Add(1, It.IsAny<int>()), Times.Once);")]
    [InlineData("mock.Verify(c => c.Name.Set(\"a\"), Times.Once);")]
    [InlineData("mock.Verify(c => c.Name, Times.Once);")]
    [InlineData("mock.Raise(x => x.Changed += null);")]
    [InlineData("mock.VerifyNoOtherCalls();")]
    [InlineData("http.Setup(r => r.Post(It.IsAny<string>(), It.Is<int>(v => v > 1)).Returns(System.Net.HttpStatusCode.OK));")]
    [InlineData("http.Setup(r => r.Send(It.IsAny<System.Net.Http.HttpRequestMessage>()).Returns(System.Net.HttpStatusCode.OK));")]
    [InlineData("http.Verify(r => r.Get(It.IsAny<string>()), Times.Once);")]
    public async Task Valid_usage_reports_nothing(string body)
        => Assert.Empty(await AnalyzerRunner.RunAsync(body));

    [Theory]
    [InlineData("mock.Setup(b => { b.Clear(); return b.Add(1, 2).Returns(3); });")]
    [InlineData("mock.Setup(b => { return b.Clear(); });")]
    [InlineData("Func<IMockedMembers<ICalculator>, ICompletedSetup> setup = b => b.Clear(); mock.Setup(setup);")]
    [InlineData("mock.Verify(c => { c.Clear(); return c.Add(1, 2); }, Times.Once);")]
    [InlineData("http.Setup(r => { return r.Get(\"a\").Returns(System.Net.HttpStatusCode.OK); });")]
    public async Task Lambda_not_an_expression(string body)
        => Assert.Equal(["DOPPEL001"], await AnalyzerRunner.RunAsync(body));

    [Theory]
    [InlineData("mock.Setup(b => b.Add(1, 2));", "CS0266")]
    [InlineData("mock.Setup(b => b.Name);", "CS0266")]
    [InlineData("mock.Setup(b => b.Add(1, 2).Callback(() => { }));", "CS1593")]
    [InlineData("mock.Setup(b => b.Add(1, \"2\").Returns(3));", "CS1503")]
    [InlineData("mock.Setup(b => b.Add(1, 2).ReturnsUsing((int a) => a));", "CS1593")]
    [InlineData("mock.Setup(b => b.Add(1, 2).Returns(\"3\"));", "CS1503")]
    [InlineData("mock.Verify(c => c.Add(1, 2).Returns(3), Times.Once);", "CS0266")]
    [InlineData("mock.Setup(b => b.TryParse(It.IsAny<string>(), 5).Returns(true));", "CS1620")]
    [InlineData("mock.Setup(b => b.TryParse(It.IsAny<string>(), It.IsAny<int>()).Returns(true));", "CS1620")]
    [InlineData("mock.Setup(b => b.TryParse(It.IsAny<string>(), ref It.Ref(5)).Returns(true));", "CS1620")]
    [InlineData("mock.Setup(b => b.Accumulate(5, 1).Returns(true));", "CS1620")]
    [InlineData("mock.Setup(b => b.Accumulate(It.IsAny<int>(), 1).Returns(true));", "CS1620")]
    [InlineData("mock.Setup(b => b.Add(1, 2).Returns((_, _) => 3));", "CS1660")]
    [InlineData("http.Setup(r => r.Get(\"a\"));", "CS0266")]
    [InlineData("http.Setup(r => r.Post(\"a\").Returns(System.Net.HttpStatusCode.OK));", "CS7036")]
    [InlineData("http.Verify(r => r.Get(\"a\").Returns(System.Net.HttpStatusCode.OK), Times.Once);", "CS0266")]
    public async Task Misuse_does_not_compile(string body, string error)
        => Assert.Contains(error, await AnalyzerRunner.CompileErrorsAsync(body));

    [Theory]
    [InlineData("calculator.Add(It.IsAny<int>(), 1);")]
    [InlineData("var any = It.IsAny<int>(); calculator.Add(any, 1);")]
    [InlineData("mock.Setup(b => b.Add(1, 2).Returns(It.IsAny<int>()));")]
    [InlineData("calculator.TryParse(\"1\", out It.Out(5));")]
    [InlineData("mock.Setup(b => b.Add(Math.Max(It.IsAny<int>(), 1), 1).Returns(1));")]
    [InlineData("http.Setup(r => r.Get(\"a\").Returns(System.Net.HttpStatusCode.OK, It.IsAny<int>()));")]
    public async Task Matcher_outside_a_lambda(string body)
        => Assert.Equal(["DOPPEL002"], await AnalyzerRunner.RunAsync(body));

    [Theory]
    [InlineData("mock.Setup(b => b.Add(It.IsAny<int>(), It.IsAny<int>()));")]
    [InlineData("mock.Setup(b => b.Add(It.IsAny<int>(), It.IsAny<int>()).Returns(\"3\"));")]
    [InlineData("mock.Verify(c => c.Add(It.IsAny<int>(), It.Is<int>(v => v > 1)).Returns(3), Times.Once);")]
    public async Task Matchers_in_a_Setup_that_does_not_compile_report_nothing(string body)
        => Assert.Empty(await AnalyzerRunner.RunWithErrorsAsync(body));
}
