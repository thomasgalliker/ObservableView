using System.Diagnostics;

namespace ObservableViewSample.Model
{
    [DebuggerDisplay("Mall: {this.Title}, {this.Level}")]
    public class Mall
    {
        public Mall(string title, string level, string phoneNumber)
        {
            this.Title = title;
            this.Level = level;
            this.PhoneNumber = phoneNumber;
        }

        public string Title { get; set; }

        /// <summary>
        /// The floor(s) the shop is located on, e.g. "Level 1" or "Boulevard Shops".
        /// </summary>
        public string Level { get; set; }

        public string PhoneNumber { get; set; }

        /// <summary>
        /// Level and phone number, separated by " | ".
        /// </summary>
        public string Subtitle => string.IsNullOrEmpty(this.PhoneNumber) ? this.Level : $"{this.Level} | {this.PhoneNumber}";
    }
}
