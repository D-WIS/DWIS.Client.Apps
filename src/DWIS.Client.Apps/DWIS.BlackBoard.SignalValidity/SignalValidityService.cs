using DWIS.API.DTO;
using DWIS.Client.ReferenceImplementation;
using DWIS.SPARQL.Utils;
using DWIS.Vocabulary.Schemas;
using System.Collections.Concurrent;

namespace DWIS.BlackBoard.SignalValidity
{
    /// <summary>
    /// Keeps the list of signals per provider (same query as BlackBoard.Explorer),
    /// finds the validity variable of each signal and reads / writes values on the blackboard.
    /// </summary>
    public class SignalValidityService
    {
        private readonly IOPCUADWISClient _dwisClient;

        private readonly ConcurrentDictionary<NodeIdentifier, ConcurrentBag<NodeIdentifier>> _variablesPerProvider = new();

        // Cache: signal -> validity variable (null when the signal has none)
        private readonly ConcurrentDictionary<NodeIdentifier, NodeIdentifier?> _validityVariables = new();

        /// <summary>
        /// Called (on a background task) when new signals or providers appear on the blackboard.
        /// </summary>
        public event Action? SignalsChanged;

        public SignalValidityService(IOPCUADWISClient dwisClient)
        {
            _dwisClient = dwisClient;
        }

        public void Init()
        {
            string providerNameVariable = "?providerName";
            QueryBuilder builder = new QueryBuilder();
            builder.SelectSignal().SelectProvider();
            builder.AddSelectedVariable(providerNameVariable);
            builder.AddPatternItem("?provider", Attributes.DataProvider_ProviderName, providerNameVariable);
            string query = builder.Build();

            var initial = _dwisClient.RegisterQuery(query, CallBack);

            if (initial != default && !string.IsNullOrEmpty(initial.jsonQueryDiff))
            {
                var diff = QueryResultsDiff.FromJsonString(initial.jsonQueryDiff);
                CallBack(diff);
            }
        }

        public List<NodeIdentifier> GetProviders()
        {
            var providers = _variablesPerProvider.Keys.ToList();
            providers.Sort(CompareNodes);
            return providers;
        }

        public List<NodeIdentifier> GetSignalsForProvider(NodeIdentifier providerID)
        {
            if (_variablesPerProvider.TryGetValue(providerID, out var signals))
            {
                var list = signals.Distinct().ToList();
                list.Sort(CompareNodes);
                return list;
            }
            return new List<NodeIdentifier>();
        }

        /// <summary>
        /// Returns the validity variable of a signal, or null if it has none.
        /// The result is cached: the blackboard is queried only once per signal.
        /// </summary>
        public NodeIdentifier? GetValidityVariable(NodeIdentifier signal)
        {
            if (_validityVariables.TryGetValue(signal, out var cached))
            {
                return cached;
            }

            NodeIdentifier? valid = null;
            try
            {
                string validQuery = new QueryBuilder().AddSelectedVariable("?valid").AddPatternItem(
                    QueryBuilder.GetResourcePatternItem(signal.NameSpace, signal.ID),
                    Verbs.IsValidBy,
                    "?valid"
                    ).Build();

                var result = _dwisClient.GetQueryResult(validQuery);
                if (result != null && result.Results != null)
                {
                    valid = result.Results.Select(r => r[0]).FirstOrDefault(ni => ni != null);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Validity query failed for {signal.NameSpace}{signal.ID}: {ex.Message}");
                return null; // not cached: try again next time
            }

            _validityVariables[signal] = valid;
            return valid;
        }

        /// <summary>
        /// Reads the current values of the given variables. Returns null if the read failed.
        /// </summary>
        public object?[]? ReadValues(IReadOnlyList<NodeIdentifier> variables)
        {
            if (variables.Count == 0)
            {
                return Array.Empty<object?>();
            }
            try
            {
                var keys = variables.Select(v => (v.NameSpace, v.ID)).ToArray();
                if (_dwisClient.ReadAnyVariables(out object[] values, keys) && values != null && values.Length == keys.Length)
                {
                    return values;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Read failed: " + ex.Message);
            }
            return null;
        }

        public object? ReadValue(NodeIdentifier variable)
        {
            var values = ReadValues(new[] { variable });
            return values?.FirstOrDefault();
        }

        /// <summary>
        /// Writes the validity flag on the blackboard. Returns true when the write succeeded.
        /// </summary>
        public bool SetValidity(NodeIdentifier validityVariable, bool isValid)
        {
            try
            {
                (string nameSpace, string id, object value, DateTime sourceTimestamp)[] outputs =
                    [(validityVariable.NameSpace, validityVariable.ID, isValid, DateTime.UtcNow)];
                return _dwisClient.UpdateAnyVariables(outputs);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Write failed: " + ex.Message);
                return false;
            }
        }

        private static int CompareNodes(NodeIdentifier ni1, NodeIdentifier ni2)
        {
            if (ni1.NameSpace != ni2.NameSpace)
            {
                return Comparer<string>.Default.Compare(ni1.NameSpace, ni2.NameSpace);
            }
            return Comparer<string>.Default.Compare(ni1.ID, ni2.ID);
        }

        private void CallBack(QueryResultsDiff diff)
        {
            if (diff != null && diff.Added != null && diff.Added.Any())
            {
                foreach (var added in diff.Added)
                {
                    if (added.Count == 3 && added.Items.All(ni => ni != null))
                    {
                        var providerID = added.Items[2];
                        var signalID = added.Items[0];
                        var bag = _variablesPerProvider.GetOrAdd(providerID, _ => new ConcurrentBag<NodeIdentifier>());
                        if (!bag.Contains(signalID))
                        {
                            bag.Add(signalID);
                        }
                    }
                }
                var handler = SignalsChanged;
                if (handler != null)
                {
                    Task.Run(handler);
                }
            }
        }
    }
}
