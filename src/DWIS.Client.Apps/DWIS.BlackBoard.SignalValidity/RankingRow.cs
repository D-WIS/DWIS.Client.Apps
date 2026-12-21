using DWIS.API.DTO;

namespace DWIS.BlackBoard.SignalValidity
{
    /// <summary>
    /// One signal in the ranking table.
    /// </summary>
    public class RankingRow
    {
        public RankingRow(NodeIdentifier signal)
        {
            Signal = signal;
        }

        public NodeIdentifier Signal { get; }

        /// <summary>The full address of the signal.</summary>
        public string Uri => Signal.NameSpace + Signal.ID;

        /// <summary>The score the selected rater gave earlier, null if it never rated this signal.</summary>
        public double? CurrentScore { get; set; }

        /// <summary>True: the signal takes part in the ranking. False: it gets no score.</summary>
        public bool Ranked { get; set; } = true;
    }
}
