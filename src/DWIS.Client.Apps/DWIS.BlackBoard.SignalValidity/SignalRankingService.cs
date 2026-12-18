using DWIS.API.DTO;
using DWIS.Client.ReferenceImplementation;
using DWIS.SPARQL.Utils;
using DWIS.Vocabulary.Schemas;
using System.Globalization;
using System.Text;

namespace DWIS.BlackBoard.SignalValidity
{
    /// <summary>
    /// Reads and writes signal ratings on the blackboard: which signals a rater (a provider or an
    /// advisor) prefers. A rating is a SignalRating node of the rater, with the verbs Rates and
    /// IsRatedBy and the attribute RatingScore (0 to 1, higher is better).
    /// </summary>
    public class SignalRankingService
    {
        private const string DDHub = "http://ddhub.no/";
        private const string NodesAlias = "Nodes";

        private readonly IOPCUADWISClient _dwisClient;

        public SignalRankingService(IOPCUADWISClient dwisClient)
        {
            _dwisClient = dwisClient;
        }

        /// <summary>A signal query for the given vocabulary classes (none: all signals).</summary>
        public static string BuildQuery(IEnumerable<string?> classes)
        {
            var builder = new QueryBuilder().SelectSignal();
            foreach (var c in classes)
            {
                if (!string.IsNullOrEmpty(c))
                {
                    builder.AddClasses(c);
                }
            }
            return builder.Build();
        }

        /// <summary>The names of the providers known on the blackboard.</summary>
        public List<string> GetProviderNames()
        {
            string query = new QueryBuilder().AddSelectedVariable("?providerName")
                .AddPatternItem("?provider", Attributes.DataProvider_ProviderName, "?providerName").Build();
            var result = _dwisClient.GetQueryResult(query);
            var names = new List<string>();
            if (result?.Results != null)
            {
                names = result.Results.Where(r => r.Count > 0 && r[0] != null && !string.IsNullOrEmpty(r[0].ID))
                    .Select(r => r[0].ID).Distinct().ToList();
                names.Sort(StringComparer.OrdinalIgnoreCase);
            }
            return names;
        }

        /// <summary>
        /// The signals a query returns, without repeats, in the order of the query. The signals
        /// are taken from the column "?signal", or from the first column if there is none.
        /// </summary>
        /// <param name="error">What went wrong, null when the query could be answered.</param>
        public List<NodeIdentifier> GetSignals(string query, out string? error)
        {
            error = null;
            QueryResult? result;
            try
            {
                result = _dwisClient.GetQueryResult(query);
            }
            catch (Exception ex)
            {
                error = "The query failed: " + ex.Message;
                return new List<NodeIdentifier>();
            }
            if (result == null || result.Results == null)
            {
                error = "The blackboard could not answer the query. Check that it is a valid SELECT query.";
                return new List<NodeIdentifier>();
            }
            int column = result.GetVariableColumnIndex(QueryBuilder.SIGNAL_VARIABLE);
            if (column < 0)
            {
                column = 0;
            }
            return AcquiredSignals.SignalsOf(result.Results, column);
        }

        /// <summary>
        /// What a rater said so far about a signal: its score, and the names of the rating nodes
        /// that hold it. There should be one node; there can be more when ratings were injected
        /// under different names (for example by the advisor itself and by this app).
        /// </summary>
        public class ExistingRating
        {
            public double Score { get; set; }
            public List<string> NodeNames { get; } = new();
        }

        /// <summary>The ratings a rater gave so far: address of the signal -> rating.</summary>
        public Dictionary<string, ExistingRating> GetRatings(string raterName)
        {
            string query = new QueryBuilder()
                .AddSelectedVariable(QueryBuilder.SIGNAL_VARIABLE)
                .AddSelectedVariable(QueryBuilder.RATING_SCORE_VARIABLE)
                .AddSelectedVariable(QueryBuilder.RATING_VARIABLE)
                .AddPatternItem(QueryBuilder.RATING_VARIABLE, QueryBuilder.RDFTYPE, QueryBuilder.GetClassResourceItem(Nouns.SignalRating))
                .AddPatternItem(QueryBuilder.RATING_VARIABLE, Verbs.Rates, QueryBuilder.SIGNAL_VARIABLE)
                .AddPatternItem(QueryBuilder.RATING_VARIABLE, Verbs.IsRatedBy, QueryBuilder.GetResourcePatternItem(QueryBuilder.GetProviderUri(raterName)))
                .AddPatternItem(QueryBuilder.RATING_VARIABLE, Attributes.SignalRating_RatingScore, QueryBuilder.RATING_SCORE_VARIABLE)
                .Build();
            // Only the nodes of the rater itself can be given a new score by a manifest of that rater.
            string raterNodes = QueryBuilder.GetProviderUri(raterName);
            raterNodes = raterNodes.Substring(0, raterNodes.LastIndexOf('/') + 1);
            var ratings = new Dictionary<string, ExistingRating>();
            var result = _dwisClient.GetQueryResult(query);
            if (result?.Results != null)
            {
                foreach (var row in result.Results)
                {
                    if (row.Count >= 3 && row[0] != null && row[1] != null && row[2] != null
                        && double.TryParse(row[1].ID, NumberStyles.Float, CultureInfo.InvariantCulture, out double score))
                    {
                        string uri = row[0].NameSpace + row[0].ID;
                        if (!ratings.TryGetValue(uri, out var rating))
                        {
                            rating = new ExistingRating { Score = score };
                            ratings[uri] = rating;
                        }
                        // With several scores for a signal the best one counts, as in an ordered query.
                        rating.Score = Math.Max(rating.Score, score);
                        string node = row[2].NameSpace + row[2].ID;
                        if (node.StartsWith(raterNodes, StringComparison.Ordinal))
                        {
                            string name = node.Substring(raterNodes.Length);
                            if (name.Length > 0 && !name.Contains('/') && !rating.NodeNames.Contains(name))
                            {
                                rating.NodeNames.Add(name);
                            }
                        }
                    }
                }
            }
            return ratings;
        }

        /// <summary>
        /// The scores for a ranking: the first signal gets 1, the last one gets 1/n, evenly spread.
        /// </summary>
        public static List<(NodeIdentifier signal, double score)> ScoresFor(IReadOnlyList<NodeIdentifier> rankedSignals)
        {
            int n = rankedSignals.Count;
            var scores = new List<(NodeIdentifier, double)>();
            for (int i = 0; i < n; i++)
            {
                scores.Add((rankedSignals[i], Math.Round((n - i) / (double)n, 4)));
            }
            return scores;
        }

        /// <summary>
        /// The manifest that states the ratings of a rater. A signal that the rater already rated
        /// keeps its rating node(s), so the new score replaces the earlier one. A signal rated for
        /// the first time gets one rating node with a fixed name.
        /// </summary>
        /// <param name="existing">What the rater said so far, from <see cref="GetRatings"/>; null if not known.</param>
        public static ManifestFile BuildManifest(string raterName, IReadOnlyList<(NodeIdentifier signal, double score)> ratings, IReadOnlyDictionary<string, ExistingRating>? existing = null)
        {
            var manifest = new ManifestFile
            {
                ManifestName = raterName + "-SignalRatings",
                Provider = new InjectionProvider { Name = raterName },
                InjectionInformation = new InjectionInformation
                {
                    InjectedNodesNamespaceAlias = NodesAlias,
                    InjectedVariablesNamespaceAlias = "Variables",
                    ProvidedVariablesNamespaceAlias = "ProvidedVariables",
                },
                InjectedNodes = new List<InjectedNode>(),
                InjectedReferences = new List<InjectedReference>(),
            };
            var rater = Split(QueryBuilder.GetProviderUri(raterName));
            foreach (var (signal, score) in ratings)
            {
                var names = new List<string>();
                if (existing != null && existing.TryGetValue(signal.NameSpace + signal.ID, out var known))
                {
                    names.AddRange(known.NodeNames);
                }
                if (names.Count == 0)
                {
                    names.Add(RatingNodeName(signal));
                }
                foreach (string name in names)
                {
                var rating = new NodeIdentifier { NameSpace = NodesAlias, ID = name };
                manifest.InjectedNodes.Add(new InjectedNode
                {
                    BrowseName = name,
                    DisplayName = name,
                    UniqueName = name,
                    TypeDictionaryURI = Nouns.SignalRating,
                    Fields = new List<Field>
                    {
                        new Field { FieldName = Attributes.SignalRating_RatingScore, FieldValue = score.ToString("0.####", CultureInfo.InvariantCulture) }
                    },
                });
                manifest.InjectedReferences.Add(new InjectedReference { Subject = rating, VerbURI = DDHub + Verbs.Rates, Object = Split(signal.NameSpace + signal.ID) });
                manifest.InjectedReferences.Add(new InjectedReference { Subject = rating, VerbURI = DDHub + Verbs.IsRatedBy, Object = rater });
                }
            }
            return manifest;
        }

        /// <summary>Sends the ratings to the blackboard. Returns null on success, otherwise what went wrong.</summary>
        public string? Inject(ManifestFile manifest)
        {
            try
            {
                var result = _dwisClient.Inject(manifest);
                if (result != null && result.Success)
                {
                    return null;
                }
                return "The blackboard did not accept the manifest.";
            }
            catch (Exception ex)
            {
                return "The injection failed: " + ex.Message;
            }
        }

        /// <summary>A name for the rating node of a signal: always the same for the same signal.</summary>
        public static string RatingNodeName(NodeIdentifier signal)
        {
            string uri = signal.NameSpace + signal.ID;
            if (uri.StartsWith(DDHub, StringComparison.Ordinal))
            {
                uri = uri.Substring(DDHub.Length);
            }
            var name = new StringBuilder("Rating_");
            foreach (char c in uri)
            {
                name.Append(char.IsLetterOrDigit(c) ? c : '_');
            }
            return name.ToString();
        }

        // A node of another provider is given by its full address: the blackboard joins the two parts with "/".
        private static NodeIdentifier Split(string uri)
        {
            int slash = uri.LastIndexOf('/');
            return new NodeIdentifier { NameSpace = uri.Substring(0, slash), ID = uri.Substring(slash + 1) };
        }
    }
}
