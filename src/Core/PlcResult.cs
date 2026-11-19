using System;

namespace NWPLC
{
    /// <summary>
    /// Standard operation result response format for PLC communication in NWPLC.
    /// Provides three primary properties: IsSuccess, Data, and ErrorMessage.
    /// </summary>
    public class PlcResult
    {
        /// <summary>
        /// Operation success status (true if successful, false if failed).
        /// </summary>
        public bool IsSuccess { get; set; }

        /// <summary>
        /// Returned operation data (null for non-generic operations such as Connect, Disconnect, or Write).
        /// </summary>
        public object? Data { get; set; }

        /// <summary>
        /// Error message when operation fails. Empty string if successful.
        /// </summary>
        public string ErrorMessage { get; set; } = string.Empty;

        /// <summary>
        /// Alias for ErrorMessage for backward compatibility.
        /// </summary>
        public string Message
        {
            get
            {
                return ErrorMessage;
            }
            set
            {
                ErrorMessage = value;
            }
        }

        /// <summary>
        /// Numeric error code (0 = Success, negative or protocol-specific code on failure).
        /// </summary>
        public int ErrorCode { get; set; }

        /// <summary>
        /// Initializes a new instance of <see cref="PlcResult"/>.
        /// </summary>
        public PlcResult()
        {
            IsSuccess = false;
            Data = null;
            ErrorMessage = string.Empty;
            ErrorCode = 0;
        }

        /// <summary>
        /// Initializes a new instance of <see cref="PlcResult"/> with complete parameters.
        /// </summary>
        public PlcResult(bool isSuccess, string errorMessage = "", int errorCode = 0)
        {
            IsSuccess = isSuccess;
            Data = null;
            if (errorMessage != null)
            {
                ErrorMessage = errorMessage;
            }
            else
            {
                ErrorMessage = string.Empty;
            }
            ErrorCode = errorCode;
        }

        /// <summary>
        /// Creates a successful operation result without return data (e.g. for Connect, Disconnect, or Write).
        /// </summary>
        public static PlcResult Ok()
        {
            return new PlcResult(true, string.Empty, 0);
        }

        /// <summary>
        /// Creates a successful operation result with an optional message.
        /// </summary>
        public static PlcResult Ok(string message)
        {
            return new PlcResult(true, string.Empty, 0);
        }

        /// <summary>
        /// Alias for Ok() for backward compatibility.
        /// </summary>
        public static PlcResult Success(string message = "")
        {
            return new PlcResult(true, string.Empty, 0);
        }

        /// <summary>
        /// Creates a successful operation result carrying strongly-typed data.
        /// </summary>
        public static PlcResult<T> Ok<T>(T data)
        {
            return new PlcResult<T>(data);
        }

        /// <summary>
        /// Alias for Ok&lt;T&gt;(data) for backward compatibility.
        /// </summary>
        public static PlcResult<T> Success<T>(T data)
        {
            return new PlcResult<T>(data);
        }

        /// <summary>
        /// Creates a failed non-generic operation result with error message and error code.
        /// </summary>
        public static PlcResult Fail(string errorMessage, int errorCode = -1)
        {
            return new PlcResult(false, errorMessage, errorCode);
        }

        /// <summary>
        /// Alias for Fail() for backward compatibility.
        /// </summary>
        public static PlcResult Failure(string errorMessage, int errorCode = -1)
        {
            return new PlcResult(false, errorMessage, errorCode);
        }

        /// <summary>
        /// Creates a failed generic operation result with error message and error code.
        /// </summary>
        public static PlcResult<T> Fail<T>(string errorMessage, int errorCode = -1)
        {
            return new PlcResult<T>(default!, false, errorMessage, errorCode);
        }

        /// <summary>
        /// Alias for Fail&lt;T&gt;() for backward compatibility.
        /// </summary>
        public static PlcResult<T> Failure<T>(string errorMessage, int errorCode = -1)
        {
            return new PlcResult<T>(default!, false, errorMessage, errorCode);
        }

        /// <summary>
        /// Returns a string representation of the operation result.
        /// </summary>
        public override string ToString()
        {
            if (IsSuccess == true)
            {
                return "[Success]";
            }
            else
            {
                return "[Failed] Code: " + ErrorCode + " - " + ErrorMessage;
            }
        }

        /// <summary>
        /// Implicit conversion to bool for convenient if (result) condition checking.
        /// </summary>
        public static implicit operator bool(PlcResult? result)
        {
            if (result == null)
            {
                return false;
            }
            return result.IsSuccess;
        }
    }

    /// <summary>
    /// Standard operation result response format carrying strongly-typed data (T).
    /// Provides three primary properties: IsSuccess, Data (type T), and ErrorMessage.
    /// </summary>
    /// <typeparam name="T">Data type of the read result (e.g. bool, short, ushort, int, uint, float, double, string, or array).</typeparam>
    public class PlcResult<T> : PlcResult
    {
        private T _data = default!;

        /// <summary>
        /// Strongly-typed operation data of type T.
        /// </summary>
        public new T Data
        {
            get
            {
                return _data;
            }
            set
            {
                _data = value;
                base.Data = value;
            }
        }

        /// <summary>
        /// Alias for Data for backward compatibility.
        /// </summary>
        public T Content
        {
            get
            {
                return Data;
            }
            set
            {
                Data = value;
            }
        }

        /// <summary>
        /// Initializes an empty instance of <see cref="PlcResult{T}"/>.
        /// </summary>
        public PlcResult() : base(false, string.Empty, 0)
        {
            Data = default!;
        }

        /// <summary>
        /// Initializes a successful operation result with data.
        /// </summary>
        public PlcResult(T data) : base(true, string.Empty, 0)
        {
            Data = data;
        }

        /// <summary>
        /// Initializes an operation result with data, success status, error message, and error code.
        /// </summary>
        public PlcResult(T data, bool isSuccess, string errorMessage = "", int errorCode = 0)
            : base(isSuccess, errorMessage, errorCode)
        {
            Data = data;
        }

        /// <summary>
        /// Creates a successful operation result carrying strongly-typed data.
        /// </summary>
        public static PlcResult<T> Ok(T data)
        {
            return new PlcResult<T>(data);
        }

        /// <summary>
        /// Creates a failed operation result for type T.
        /// </summary>
        public new static PlcResult<T> Fail(string errorMessage, int errorCode = -1)
        {
            return new PlcResult<T>(default!, false, errorMessage, errorCode);
        }

        /// <summary>
        /// Returns a string representation of the operation result and its data.
        /// </summary>
        public override string ToString()
        {
            if (IsSuccess == true)
            {
                if (Data != null)
                {
                    return "[Success] Data: " + Data.ToString();
                }
                else
                {
                    return "[Success] Data: (null)";
                }
            }
            else
            {
                return "[Failed] Code: " + ErrorCode + " - " + ErrorMessage;
            }
        }
    }
}
