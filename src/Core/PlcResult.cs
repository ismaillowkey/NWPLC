using System;

namespace NWPLC
{
    /// <summary>
    /// Format standar response hasil operasi komunikasi PLC pada NWPLC.
    /// Memiliki tiga properti utama: IsSuccess, Data, dan ErrorMessage.
    /// </summary>
    public class PlcResult
    {
        /// <summary>
        /// Status keberhasilan operasi (true jika sukses, false jika gagal).
        /// </summary>
        public bool IsSuccess { get; set; }

        /// <summary>
        /// Data kembalian operasi (berisi null pada operasi non-generik seperti Connect, Disconnect, atau Write).
        /// </summary>
        public object? Data { get; set; }

        /// <summary>
        /// Pesan error ketika operasi gagal. Berisi string kosong jika operasi berhasil.
        /// </summary>
        public string ErrorMessage { get; set; } = string.Empty;

        /// <summary>
        /// Alias untuk ErrorMessage demi kompatibilitas ke kode lama.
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
        /// Kode error numerik (0 = Sukses, negatif atau kode spesifik protokol jika gagal).
        /// </summary>
        public int ErrorCode { get; set; }

        /// <summary>
        /// Inisialisasi instance baru dari PlcResult.
        /// </summary>
        public PlcResult()
        {
            IsSuccess = false;
            Data = null;
            ErrorMessage = string.Empty;
            ErrorCode = 0;
        }

        /// <summary>
        /// Inisialisasi instance PlcResult dengan parameter lengkap.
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
        /// Membuat hasil operasi sukses tanpa data kembalian (misalnya untuk Connect / Disconnect / Write).
        /// </summary>
        public static PlcResult Ok()
        {
            return new PlcResult(true, string.Empty, 0);
        }

        /// <summary>
        /// Membuat hasil operasi sukses dengan pesan opsional.
        /// </summary>
        public static PlcResult Ok(string message)
        {
            return new PlcResult(true, string.Empty, 0);
        }

        /// <summary>
        /// Alias untuk Ok() demi kompatibilitas.
        /// </summary>
        public static PlcResult Success(string message = "")
        {
            return new PlcResult(true, string.Empty, 0);
        }

        /// <summary>
        /// Membuat hasil operasi sukses yang membawa data strongly-typed.
        /// </summary>
        public static PlcResult<T> Ok<T>(T data)
        {
            return new PlcResult<T>(data);
        }

        /// <summary>
        /// Alias untuk Ok&lt;T&gt;(data) demi kompatibilitas.
        /// </summary>
        public static PlcResult<T> Success<T>(T data)
        {
            return new PlcResult<T>(data);
        }

        /// <summary>
        /// Membuat hasil operasi gagal untuk non-generik dengan pesan error dan kode error.
        /// </summary>
        public static PlcResult Fail(string errorMessage, int errorCode = -1)
        {
            return new PlcResult(false, errorMessage, errorCode);
        }

        /// <summary>
        /// Alias untuk Fail() demi kompatibilitas.
        /// </summary>
        public static PlcResult Failure(string errorMessage, int errorCode = -1)
        {
            return new PlcResult(false, errorMessage, errorCode);
        }

        /// <summary>
        /// Membuat hasil operasi gagal untuk generik dengan pesan error dan kode error.
        /// </summary>
        public static PlcResult<T> Fail<T>(string errorMessage, int errorCode = -1)
        {
            return new PlcResult<T>(default!, false, errorMessage, errorCode);
        }

        /// <summary>
        /// Alias untuk Fail&lt;T&gt;() demi kompatibilitas.
        /// </summary>
        public static PlcResult<T> Failure<T>(string errorMessage, int errorCode = -1)
        {
            return new PlcResult<T>(default!, false, errorMessage, errorCode);
        }

        /// <summary>
        /// Menampilkan representasi string dari hasil operasi.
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
        /// Konversi implisit ke bool untuk kemudahan pengecekan kondisi if (result).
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
    /// Format standar response hasil operasi PLC yang mengembalikan data strongly-typed (T).
    /// Memiliki tiga properti utama: IsSuccess, Data (tipe T), dan ErrorMessage.
    /// </summary>
    /// <typeparam name="T">Tipe data hasil pembacaan (misal: bool, short, ushort, int, uint, float, double, string, atau array).</typeparam>
    public class PlcResult<T> : PlcResult
    {
        private T _data = default!;

        /// <summary>
        /// Data hasil pembacaan dengan tipe strongly-typed T.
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
        /// Alias untuk Data demi kompatibilitas ke kode lama.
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
        /// Inisialisasi instance kosong PlcResult&lt;T&gt;.
        /// </summary>
        public PlcResult() : base(false, string.Empty, 0)
        {
            Data = default!;
        }

        /// <summary>
        /// Inisialisasi hasil operasi sukses dengan data.
        /// </summary>
        public PlcResult(T data) : base(true, string.Empty, 0)
        {
            Data = data;
        }

        /// <summary>
        /// Inisialisasi hasil operasi dengan data, status sukses, pesan error, dan kode error.
        /// </summary>
        public PlcResult(T data, bool isSuccess, string errorMessage = "", int errorCode = 0)
            : base(isSuccess, errorMessage, errorCode)
        {
            Data = data;
        }

        /// <summary>
        /// Membuat hasil operasi sukses yang membawa data strongly-typed.
        /// </summary>
        public static PlcResult<T> Ok(T data)
        {
            return new PlcResult<T>(data);
        }

        /// <summary>
        /// Membuat hasil operasi gagal untuk tipe T.
        /// </summary>
        public new static PlcResult<T> Fail(string errorMessage, int errorCode = -1)
        {
            return new PlcResult<T>(default!, false, errorMessage, errorCode);
        }

        /// <summary>
        /// Menampilkan representasi string dari hasil operasi dan datanya.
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
