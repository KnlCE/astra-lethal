// SPDX-License-Identifier: MIT
using System;
using System.Reflection;
using Astra.Sdk;
using UnityEngine;

namespace AstraLethal
{
    /// <summary>
    /// What a foundation newer than the one this integration builds against has, found by name: her carrier
    /// (<c>Her.Carrier</c>: what she stands on that moves) and a cut (<c>Her.Cut()</c>: she was put somewhere
    /// at once). An older foundation has neither, and this does nothing. Called directly once the integration
    /// builds against a foundation that has them.
    /// </summary>
    static class Newer
    {
        static readonly FieldInfo CarrierField = typeof(Her).GetField("Carrier", BindingFlags.Public | BindingFlags.Instance);
        static readonly MethodInfo CutMethod = typeof(Her).GetMethod("Cut", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);

        /// <summary>The foundation measures her motion against her carrier: her speed on the ship's floor is her
        /// own walk, not its flight.</summary>
        public static bool HasCarrier => CarrierField != null && CarrierField.FieldType == typeof(Transform);

        /// <summary>She stands on <paramref name="carrier"/> (null: the world).</summary>
        public static void Carrier(Her her, Transform carrier)
        {
            if (!HasCarrier || ReferenceEquals(CarrierField.GetValue(her), carrier)) return;
            CarrierField.SetValue(her, carrier);
        }

        /// <summary>She was just put somewhere at once: her hair keeps its shape instead of swinging from the jump.</summary>
        public static void Cut(Her her) => CutMethod?.Invoke(her, null);
    }
}
