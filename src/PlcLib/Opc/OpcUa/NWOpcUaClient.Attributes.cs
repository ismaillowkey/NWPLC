using Opc.Ua;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace NWPLC
{
    public sealed class OpcUaAttributeRow
    {
        public string Attribute { get; }
        public string Value { get; }
        public int Level { get; }

        public OpcUaAttributeRow(string attribute, string value, int level = 0)
        {
            Attribute = attribute;
            Value = value;
            Level = level;
        }
    }

    public sealed class OpcUaNodeAttributes
    {
        public string Address { get; }
        public IReadOnlyList<OpcUaAttributeRow> Rows { get; }

        public OpcUaNodeAttributes(string address, IReadOnlyList<OpcUaAttributeRow> rows)
        {
            Address = address;
            Rows = rows;
        }
    }

    public sealed partial class NWOpcUaClient
    {
        public Task<PlcResult<OpcUaNodeAttributes>> ReadAttributesAsync(string address)
        {
            return ExecuteAsync(async () =>
            {
                var node = NodeId.Parse(address);
                uint[] attributes =
                {
                    Attributes.NodeId, Attributes.NodeClass, Attributes.BrowseName,
                    Attributes.DisplayName, Attributes.Description, Attributes.Value,
                    Attributes.DataType, Attributes.ValueRank, Attributes.ArrayDimensions,
                    Attributes.AccessLevel, Attributes.UserAccessLevel,
                    Attributes.MinimumSamplingInterval, Attributes.Historizing,
                    Attributes.WriteMask, Attributes.UserWriteMask,
                    Attributes.RolePermissions, Attributes.UserRolePermissions,
                    Attributes.AccessRestrictions, Attributes.AccessLevelEx
                };
                var requests = new ReadValueIdCollection();
                foreach (uint attribute in attributes)
                    requests.Add(new ReadValueId { NodeId = node, AttributeId = attribute });

                var response = await session!.ReadAsync(null, 0, TimestampsToReturn.Both,
                    requests, CancellationToken.None).ConfigureAwait(false);
                if (response.Results.Count != attributes.Length)
                    throw new InvalidOperationException("Unexpected number of OPC UA attributes.");

                var values = new Dictionary<uint, DataValue>();
                for (int i = 0; i < attributes.Length; i++)
                    values.Add(attributes[i], response.Results[i]);

                var rows = new List<OpcUaAttributeRow>();
                Add(rows, values, Attributes.NodeId, "NodeId");
                rows.Add(new OpcUaAttributeRow("NamespaceIndex", node.NamespaceIndex.ToString(CultureInfo.InvariantCulture), 1));
                rows.Add(new OpcUaAttributeRow("IdentifierType", node.IdType.ToString(), 1));
                rows.Add(new OpcUaAttributeRow("Identifier", Format(node.Identifier), 1));
                Add(rows, values, Attributes.NodeClass, "NodeClass");
                Add(rows, values, Attributes.BrowseName, "BrowseName");
                Add(rows, values, Attributes.DisplayName, "DisplayName");
                Add(rows, values, Attributes.Description, "Description");

                Add(rows, values, Attributes.Value, "Value");
                var value = values[Attributes.Value];
                rows.Add(new OpcUaAttributeRow("SourceTimestamp", FormatDate(value.SourceTimestamp), 1));
                rows.Add(new OpcUaAttributeRow("SourcePicoseconds", value.SourcePicoseconds.ToString(CultureInfo.InvariantCulture), 1));
                rows.Add(new OpcUaAttributeRow("ServerTimestamp", FormatDate(value.ServerTimestamp), 1));
                rows.Add(new OpcUaAttributeRow("ServerPicoseconds", value.ServerPicoseconds.ToString(CultureInfo.InvariantCulture), 1));
                rows.Add(new OpcUaAttributeRow("StatusCode", value.StatusCode.ToString(), 1));

                Add(rows, values, Attributes.DataType, "DataType");
                if (values[Attributes.DataType].Value is NodeId dataType)
                {
                    rows.Add(new OpcUaAttributeRow("NamespaceIndex", dataType.NamespaceIndex.ToString(CultureInfo.InvariantCulture), 1));
                    rows.Add(new OpcUaAttributeRow("IdentifierType", dataType.IdType.ToString(), 1));
                    rows.Add(new OpcUaAttributeRow("Identifier", Format(dataType.Identifier), 1));
                }
                Add(rows, values, Attributes.ValueRank, "ValueRank");
                Add(rows, values, Attributes.ArrayDimensions, "ArrayDimensions");
                Add(rows, values, Attributes.AccessLevel, "AccessLevel");
                Add(rows, values, Attributes.UserAccessLevel, "UserAccessLevel");
                Add(rows, values, Attributes.AccessLevelEx, "AccessLevelEx");
                Add(rows, values, Attributes.MinimumSamplingInterval, "MinimumSamplingInterval");
                Add(rows, values, Attributes.Historizing, "Historizing");
                Add(rows, values, Attributes.WriteMask, "WriteMask");
                Add(rows, values, Attributes.UserWriteMask, "UserWriteMask");
                Add(rows, values, Attributes.RolePermissions, "RolePermissions");
                Add(rows, values, Attributes.UserRolePermissions, "UserRolePermissions");
                Add(rows, values, Attributes.AccessRestrictions, "AccessRestrictions");
                return new OpcUaNodeAttributes(address, rows);
            });
        }

        private static void Add(List<OpcUaAttributeRow> rows, Dictionary<uint, DataValue> values,
            uint id, string name)
        {
            var value = values[id];
            if (StatusCode.IsBad(value.StatusCode))
            {
                rows.Add(new OpcUaAttributeRow(name, value.StatusCode.ToString()));
                return;
            }

            string text = Format(value.Value);
            if (id == Attributes.DataType && value.Value is NodeId dataType)
                text = FormatDataType(dataType);
            if (id == Attributes.ValueRank && value.Value is int rank && rank == -1)
                text = "-1 (Scalar)";
            if ((id == Attributes.AccessLevel || id == Attributes.UserAccessLevel) &&
                value.Value is byte access)
                text = FormatAccess(access);
            rows.Add(new OpcUaAttributeRow(name, text));
        }

        private static string FormatDataType(NodeId dataType)
        {
            if (dataType.NamespaceIndex == 0 && dataType.Identifier is uint number &&
                number <= (uint)BuiltInType.DiagnosticInfo)
            {
                string? name = Enum.GetName(typeof(BuiltInType), (int)number);
                if (name != null)
                    return name;
            }
            return dataType.ToString();
        }

        private static string FormatAccess(byte access)
        {
            var names = new List<string>();
            if ((access & 1) != 0)
                names.Add("CurrentRead");
            if ((access & 2) != 0)
                names.Add("CurrentWrite");
            if ((access & 4) != 0)
                names.Add("HistoryRead");
            if ((access & 8) != 0)
                names.Add("HistoryWrite");
            if ((access & 16) != 0)
                names.Add("SemanticChange");
            return names.Count == 0 ? access.ToString(CultureInfo.InvariantCulture) : string.Join(", ", names);
        }

        private static string Format(object? value)
        {
            if (value == null)
                return "Null";
            if (value is LocalizedText localized)
                return "\"" + localized.Locale + "\", \"" + localized.Text + "\"";
            if (value is QualifiedName qualified)
                return qualified.NamespaceIndex + ", \"" + qualified.Name + "\"";
            if (value is IEnumerable sequence && !(value is string))
            {
                var parts = new List<string>();
                foreach (object item in sequence)
                    parts.Add(Convert.ToString(item, CultureInfo.InvariantCulture) ?? "");
                return string.Join(", ", parts);
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        private static string FormatDate(DateTime date)
        {
            if (date == DateTime.MinValue)
                return "";
            return date.ToLocalTime().ToString("dd-MMM-yy hh:mm:ss.fff tt", CultureInfo.InvariantCulture);
        }
    }
}

