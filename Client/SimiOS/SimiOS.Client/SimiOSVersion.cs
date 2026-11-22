/*
This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
If a copy of the MPL was not distributed with this file, You can obtain one at
http://mozilla.org/MPL/2.0/.
*/

namespace SimiOS.Client
{
    /// <summary>
    /// Version constants for SimiOS.
    /// Update the Current version for each release.
    /// </summary>
    public static class SimiOSVersion
    {
        /// <summary>
        /// The current version of SimiOS. Packaging/publish-update.sh sets it when publishing an update
        /// (the game compares it with the server's latest.json, Services/UpdateService).
        /// </summary>
        public const string Current = "1.1.2";
    }
}
