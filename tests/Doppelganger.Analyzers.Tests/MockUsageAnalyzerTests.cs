namespace Doppelganger.Analyzers.Tests;

public class MockUsageAnalyzerTests
{
    [Theory]
    [InlineData("mock.Setup(b => b.Add(1, 2).Returns(3));")]
    [InlineData("mock.Setup(b => b.Add(1, Any<int>()).ReturnsUsing((a, b) => a + b));")]
    [InlineData("mock.Setup(b => b.Add(Any<int>(a => a > 1), Doppelganger.Arguments.Any<int>()).Throws(new Exception()));")]
    [InlineData("mock.Setup(b => b.Add(Not(0), Arguments.Any<int>()).Returns(1));")]
    [InlineData("mock.Setup(b => b.TryParse(Any<string>(), out Out(5)).Returns(true));")]
    [InlineData("mock.Setup(b => b.TryParse(Any<string>(), out _).ReturnsUsing((string text, out int value) => int.TryParse(text, out value)));")]
    [InlineData("mock.Setup(b => b.Dispose(calculator as IDisposable));")]
    [InlineData("var total = 5; mock.Setup(b => b.Accumulate(ref total, 1).Returns(true));")]
    [InlineData("mock.Setup(b => b.Name.Returns(\"a\"));")]
    [InlineData("mock.Setup(b => b.Name.Set(Any<string>()));")]
    [InlineData("mock.Setup(b => b.Indexer(Any<int>()).Returns(1));")]
    [InlineData("mock.Setup(b => b.Indexer(1).Set(2).Callback((key, value) => { }));")]
    [InlineData("mock.Setup(b => b.Accumulate(ref Ref(5), 1).Returns(true));")]
    [InlineData("mock.Setup(b => b.Indexer(1).Set(Any<int>()));")]
    [InlineData("mock.Verify(c => c.Indexer(Any<int>()).Set(Any<int>(v => v > 0)), Times.Once);")]
    [InlineData("mock.Setup(b => b.Indexer(Any<int>()).Callback(i => { }).Returns(1));")]
    [InlineData("mock.Setup(b => b.Name.Set(Any<string>(n => n.Length > 0)).ThrowsUsing(n => new Exception(n)));")]
    [InlineData("mock.Setup(b => b.Add(Any<int>(), 1).Callback((a, b) => { }).ThrowsUsing((a, b) => new Exception()));")]
    [InlineData("mock.Setup(b => b.Clear());")]
    [InlineData("mock.Verify(c => c.Add(1, Any<int>()), Times.Once);")]
    [InlineData("mock.Verify(c => c.Name.Set(\"a\"), Times.Once);")]
    [InlineData("mock.Verify(c => c.Name, Times.Once);")]
    [InlineData("mock.Raise(x => x.Changed += null);")]
    [InlineData("mock.VerifyNoOtherCalls();")]
    [InlineData("http.Setup(r => r.Post(Any<string>(), Any<int>(v => v > 1)).Returns(System.Net.HttpStatusCode.OK));")]
    [InlineData("http.Setup(r => r.Send(Any<System.Net.Http.HttpRequestMessage>()).Returns(System.Net.HttpStatusCode.OK));")]
    [InlineData("http.Verify(r => r.Get(Any<string>()), Times.Once);")]
    [InlineData("var numbers = new Mock<System.Collections.Generic.IEnumerable<int>>(); numbers.SetupExtension(e => e.Contains(Any<int>()).Returns(true));")]
    [InlineData("var numbers = new Mock<System.Collections.Generic.IEnumerable<int>>(); numbers.VerifyExtension(e => e.Any(Any<Func<int, bool>>()), Times.Once);")]
    public async Task Valid_usage_reports_nothing(string body)
        => Assert.Empty(await AnalyzerRunner.RunAsync(body));

    [Theory]
    [InlineData("mock.Setup(b => { b.Clear(); return b.Add(1, 2).Returns(3); });")]
    [InlineData("mock.Setup(b => { return b.Clear(); });")]
    [InlineData("Func<IMockedMembers<ICalculator>, ICompletedSetup> setup = b => b.Clear(); mock.Setup(setup);")]
    [InlineData("mock.Verify(c => { c.Clear(); return c.Add(1, 2); }, Times.Once);")]
    [InlineData("http.Setup(r => { return r.Get(\"a\").Returns(System.Net.HttpStatusCode.OK); });")]
    [InlineData("var numbers = new Mock<System.Collections.Generic.IEnumerable<int>>(); numbers.SetupExtension(e => { return e.Any().Returns(true); });")]
    [InlineData("var numbers = new Mock<System.Collections.Generic.IEnumerable<int>>(); numbers.VerifyExtension(e => { return e.Any(); }, Times.Once);")]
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
    [InlineData("mock.Setup(b => b.TryParse(Any<string>(), 5).Returns(true));", "CS1620")]
    [InlineData("mock.Setup(b => b.TryParse(Any<string>(), Any<int>()).Returns(true));", "CS1620")]
    [InlineData("mock.Setup(b => b.TryParse(Any<string>(), ref Ref(5)).Returns(true));", "CS1620")]
    [InlineData("mock.Setup(b => b.Accumulate(5, 1).Returns(true));", "CS1620")]
    [InlineData("mock.Setup(b => b.Accumulate(Any<int>(), 1).Returns(true));", "CS1620")]
    [InlineData("mock.Setup(b => b.Add(1, 2).Returns((_, _) => 3));", "CS1660")]
    [InlineData("http.Setup(r => r.Get(\"a\"));", "CS0266")]
    [InlineData("http.Setup(r => r.Post(\"a\").Returns(System.Net.HttpStatusCode.OK));", "CS7036")]
    [InlineData("http.Verify(r => r.Get(\"a\").Returns(System.Net.HttpStatusCode.OK), Times.Once);", "CS0266")]
    public async Task Misuse_does_not_compile(string body, string error)
        => Assert.Contains(error, await AnalyzerRunner.CompileErrorsAsync(body));

    [Theory]
    [InlineData("calculator.Add(Any<int>(), 1);")]
    [InlineData("var any = Any<int>(); calculator.Add(any, 1);")]
    [InlineData("calculator.Add(Arguments.Any<int>(), 1);")]
    [InlineData("calculator.Add(Not(0), 1);")]
    [InlineData("mock.Setup(b => b.Add(1, 2).Returns(Any<int>()));")]
    [InlineData("calculator.TryParse(\"1\", out Out(5));")]
    [InlineData("mock.Setup(b => b.Add(Math.Max(Any<int>(), 1), 1).Returns(1));")]
    [InlineData("http.Setup(r => r.Get(\"a\").Returns(System.Net.HttpStatusCode.OK, Any<int>()));")]
    [InlineData("var numbers = new Mock<System.Collections.Generic.IEnumerable<int>>(); numbers.SetupExtension(e => e.Contains(1).Returns(Any<bool>()));")]
    public async Task Matcher_outside_a_lambda(string body)
        => Assert.Equal(["DOPPEL002"], await AnalyzerRunner.RunAsync(body));

    [Theory]
    [InlineData("using var file = new System.IO.FileStaticMock(); file.Setup(s => s.ReadAllText(Any<string>()).Returns(\"t\"));")]
    [InlineData("using var file = new System.IO.FileStaticMock(); file.Setup(s => s.WriteAllText(Any<string>(), \"a\").Callback((path, text) => { }));")]
    [InlineData("using var file = new System.IO.FileStaticMock(); file.Setup(s => s.ReadAllTextAsync(Any<string>(), default).ReturnsUsing((path, token) => path));")]
    [InlineData("using var file = new System.IO.FileStaticMock(); file.Verify(s => s.Delete(System.IO.Path.Combine(\"a\", \"b\")), Times.Once);")]
    [InlineData("using var environment = new EnvironmentStaticMock(); environment.Setup(s => s.ExitCode.Set(Any<int>()));")]
    public async Task Generated_static_class_mocks_report_nothing(string body)
        => Assert.Empty(await AnalyzerRunner.RunAsync(body));

    [Theory]
    [InlineData("using var file = new StaticMock<System.IO.File>();")]
    [InlineData("StaticMock<System.IO.File>? file = null;")]
    public async Task Static_mock_of_a_static_class_points_to_its_mock_class(string body)
    {
        Assert.Contains("CS0718", await AnalyzerRunner.CompileErrorsAsync(body));
        Assert.Equal(["DOPPEL003"], await AnalyzerRunner.RunWithErrorsAsync(body));
    }

    [Fact]
    public async Task Static_mock_of_a_type_that_can_be_a_type_argument_reports_nothing()
        => Assert.Empty(await AnalyzerRunner.RunAsync("using var clock = new StaticMock<DateTime>();"));

    [Fact]
    public async Task Lambda_not_an_expression_on_a_generated_static_class_mock()
        => Assert.Equal(["DOPPEL001"], await AnalyzerRunner.RunAsync("using var file = new System.IO.FileStaticMock(); file.Setup(s => { return s.ReadAllText(\"a\").Returns(\"t\"); });"));

    [Theory]
    [InlineData("mock.Setup(b => b.Add(Any<int>(), Any<int>()));")]
    [InlineData("mock.Setup(b => b.Add(Any<int>(), Any<int>()).Returns(\"3\"));")]
    [InlineData("mock.Verify(c => c.Add(Any<int>(), Any<int>(v => v > 1)).Returns(3), Times.Once);")]
    public async Task Matchers_in_a_Setup_that_does_not_compile_report_nothing(string body)
        => Assert.Empty(await AnalyzerRunner.RunWithErrorsAsync(body));
}
