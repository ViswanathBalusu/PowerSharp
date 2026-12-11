// Style fixture: exactly one violation per rule configured in /.editorconfig (see README.md).
// File-level violations: CHARSET (this file starts with a UTF-8 BOM) and FINALNEWLINE (no newline after the last brace).
// This file is NOT part of any build. It must stay excluded from compilation.
using Microsoft.Win32.SafeHandles; // VIOLATION IMPORTS: 'System' directives must come first
using System;

namespace PowerSharp.Eng.Tests.Fixtures.Style // VIOLATION IDE0161: block-scoped namespace
{
    using System.Text; // VIOLATION IDE0065: using directive inside the namespace

    public interface Walker // VIOLATION IDE1006: interface without 'I' prefix
    {
        void Walk();
    }

    public class badType // VIOLATION IDE1006: type not PascalCase
    {
    }

    public class Box<Item> // VIOLATION IDE1006: type parameter without 'T' prefix
    {
    }

    public class Members
    {
        private const int maxItems = 3; // VIOLATION IDE1006: constant not PascalCase
        private static int _sharedCount; // VIOLATION IDE1006: private static field without 's_' prefix
        private int count; // VIOLATION IDE1006: private field without '_' prefix
        internal int total; // VIOLATION IDE1006: non-private field not PascalCase
        private int _value;

        public Members() => _value = maxItems + count + total + _sharedCount; // VIOLATION IDE0021: expression body on constructor

        public int badProperty { get; set; } // VIOLATION IDE1006: property not PascalCase

        public event EventHandler badEvent { add { } remove { } } // VIOLATION IDE1006: event not PascalCase

        public int BlockProperty { get { return _value; } } // VIOLATION IDE0025: single-line property needs an expression body

        public int AccessorBody { get { return _value; } private set => _value = value; } // VIOLATION IDE0027: block body on accessor

        public int this[int index] { get { return index; } } // VIOLATION IDE0026: single-line indexer needs an expression body

        public int ExpressionMethod() => _value; // VIOLATION IDE0022: expression body on method

        public static Members operator +(Members left, Members right) => left; // VIOLATION IDE0024: expression body on operator

        public void badMethod() // VIOLATION IDE1006: method not PascalCase
        {
            badEvent += (sender, args) => { };
        }

        public void Statements(int Param) // VIOLATION IDE1006: parameter not camelCase
        {
            if (Param > 0) return; // VIOLATION IDE0011: statement without braces

            var number = 3; // VIOLATION IDE0008: 'var' for a built-in type
            StringBuilder builder = new StringBuilder(); // VIOLATION IDE0007: explicit type where the type is apparent
            var built = Make(); // VIOLATION IDE0008: 'var' where the type is not apparent
            int LocalValue = number; // VIOLATION IDE1006: local not camelCase
            const int localConst = 1; // VIOLATION IDE1006: local constant not PascalCase
            int Twice(int x) => x * 2; // VIOLATION IDE0061: expression body on local function
            void localFunction() { } // VIOLATION IDE1006: local function not PascalCase

            localFunction();
            builder.Append(built).Append(Twice(LocalValue + localConst));
	_value = 0; // VIOLATION WHITESPACE: tab indentation
  _value = 1; // VIOLATION WHITESPACE: 2-space indentation instead of 4
            // VIOLATION WHITESPACE: trailing whitespace on the next line
            _value = 2;   
        }

        private static StringBuilder Make()
        {
            return new StringBuilder();
        }
    }
}