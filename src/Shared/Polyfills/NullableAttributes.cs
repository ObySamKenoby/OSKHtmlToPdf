namespace System.Diagnostics.CodeAnalysis
{
    // Nullable analysis attributes that are part of the base class library from .NET Core 3.0: they are compiled only for
    // netstandard2.0 and net48 (see src/Directory.Build.props). The compiler recognizes them by name, so internal copies
    // are enough.

    /// <summary>
    /// The output argument is not null when the method returns the given value
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
    internal sealed class NotNullWhenAttribute : Attribute
    {
        #region Properties

        /// <summary>
        /// Return value of the method for which the argument is not null
        /// </summary>
        public bool ReturnValue { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the attribute with the return value for which the argument is not null
        /// </summary>
        /// <param name="returnValue">Return value of the method for which the argument is not null</param>
        public NotNullWhenAttribute(bool returnValue)
        {
            ReturnValue = returnValue;
        }

        #endregion
    }

    /// <summary>
    /// The output argument may be null when the method returns the given value, even if its type does not allow it
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
    internal sealed class MaybeNullWhenAttribute : Attribute
    {
        #region Properties

        /// <summary>
        /// Return value of the method for which the argument may be null
        /// </summary>
        public bool ReturnValue { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the attribute with the return value for which the argument may be null
        /// </summary>
        /// <param name="returnValue">Return value of the method for which the argument may be null</param>
        public MaybeNullWhenAttribute(bool returnValue)
        {
            ReturnValue = returnValue;
        }

        #endregion
    }

    /// <summary>
    /// The value is not null when the member returns, even if its type allows it
    /// </summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.ReturnValue,
        Inherited = false)]
    internal sealed class NotNullAttribute : Attribute
    {
    }

    /// <summary>
    /// The method never returns normally: it always throws an exception
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    internal sealed class DoesNotReturnAttribute : Attribute
    {
    }
}
