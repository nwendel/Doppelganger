using Doppelganger.Setups;

namespace Doppelganger;

/// <summary>
/// Sets up and verifies the extension methods called on a mock's instance, on every <see cref="Mock{T}"/>:
/// <c>numbers.SetupExtension(e =&gt; e.Any().Returns(true))</c>. The package's profiler intercepts the calls the code under
/// test makes on the mock's instance; called on anything else, or by other code such as the test itself, an extension
/// method runs its real code.
/// </summary>
public static class MockExtensions
{
    extension<T>(Mock<T> mock)
        where T : class
    {
        /// <summary>
        /// Sets up one extension method called on the mock's instance, such as
        /// <c>SetupExtension(e =&gt; e.Contains(Any&lt;int&gt;()).Returns(true))</c>. The lambda must return a complete setup:
        /// methods that return a value need <c>Returns</c>, <c>ReturnsUsing</c> or <c>Throws</c>. The latest setup that
        /// matches a call wins. Without a setup, the code under test's calls get the default (strict: an exception).
        /// </summary>
        public void SetupExtension(Func<IMockedExtensions<T>, ICompletedSetup> setup)
        {
            ArgumentNullException.ThrowIfNull(mock);
            ArgumentNullException.ThrowIfNull(setup);
            var extensions = new MockedExtensions<T>(mock.Core, mock.Instance);
            mock.Core.AddSetup(extensions.Single(Mock<T>.Run(setup, extensions, nameof(SetupExtension)), nameof(SetupExtension)).CreateSetup());
        }

        /// <summary>
        /// Verifies that an extension method was called on the mock's instance the expected number of times, such as
        /// <c>VerifyExtension(e =&gt; e.Contains(Any&lt;int&gt;()), t =&gt; t.Once)</c>.
        /// </summary>
        public void VerifyExtension(Func<IMockedExtensions<T>, ICall> call, Func<IVerifyTimes, Times> times)
        {
            ArgumentNullException.ThrowIfNull(mock);
            ArgumentNullException.ThrowIfNull(call);
            var extensions = new MockedExtensions<T>(mock.Core, mock.Instance);
            mock.Core.Verify(extensions.Single(Mock<T>.Run(call, extensions, nameof(VerifyExtension)), nameof(VerifyExtension)).Matcher, times);
        }
    }
}
