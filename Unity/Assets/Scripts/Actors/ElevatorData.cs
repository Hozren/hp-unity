using System.IO;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Actors
{
    internal sealed class ElevatorData
    {
        internal readonly Vector3[] Positions = new Vector3[8], Rotations = new Vector3[8];
        internal readonly float[] MoveTimes = new float[8];
        internal Vector3? BasePosition, BaseRotation, PlacedRotation;
        internal int GotoKey, ClosingSound, OpenedSound, ClosedSound, AmbientMove, FailSound;
        internal float MoverRadius = 1024f;
        internal byte Encroachment = 1, MoverVolume = 192, MoverPitch = 64, BrushRaytraceKey;
        internal bool? Straight, TriggerTime, KeepDirection;
        internal byte? Glide;
        internal bool AuthoredTime, DynamicLight;

        internal void ReadFlag(string name, bool value)
        {
            switch (name)
            {
                case "bGoStraight": Straight = value; break;
                case "bUseTriggerMoveTime": TriggerTime = value; break;
                case "bKeepRotationDirection": KeepDirection = value; break;
                case "bDynamicLightMover": DynamicLight = value; break;
            }
        }

        internal void Read(string name, int type, int index, BinaryReader r)
        {
            if (type == 4 && name == "MoveTime") AuthoredTime = true;
            if (type == 4 && name == "MoveTimes" && (uint)index < MoveTimes.Length) MoveTimes[index] = r.ReadSingle();
            if (type == 2 && name.Equals("GotoKeyframe", System.StringComparison.OrdinalIgnoreCase)) GotoKey = r.ReadInt32();
            if (type == 4 && name == "MoverRadius") MoverRadius = r.ReadSingle();
            if (type == 1)
            {
                switch (name)
                {
                    case "MoverGlideType": Glide = r.ReadByte(); break;
                    case "MoverEncroachType": Encroachment = r.ReadByte(); break;
                    case "MoverVolume": MoverVolume = r.ReadByte(); break;
                    case "MoverPitch": MoverPitch = r.ReadByte(); break;
                    case "BrushRaytraceKey": BrushRaytraceKey = r.ReadByte(); break;
                }
            }
            if (type == 10 && (uint)index < Positions.Length)
            {
                switch (name)
                {
                    case "KeyPos": Positions[index] = Position(r); break;
                    case "BasePos": BasePosition = Position(r); break;
                    case "KeyRot": Rotations[index] = Rotation(r); break;
                    case "BaseRot": BaseRotation = Rotation(r); break;
                }
            }
            if (type == 5)
            {
                switch (name)
                {
                    case "ClosingSound": ClosingSound = UnrealPackage.Compact(r); break;
                    case "OpenedSound": OpenedSound = UnrealPackage.Compact(r); break;
                    case "ClosedSound": ClosedSound = UnrealPackage.Compact(r); break;
                    case "MoveAmbientSound": AmbientMove = UnrealPackage.Compact(r); break;
                    case "FailSound": FailSound = UnrealPackage.Compact(r); break;
                }
            }
        }

        private static Vector3 Position(BinaryReader r)
        {
            float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle();
            return new Vector3(y,z,x) * .0254f;
        }

        private static Vector3 Rotation(BinaryReader r) =>
            new Vector3(-r.ReadInt32(),r.ReadInt32(),-r.ReadInt32()) * (360f / 65536f);

        internal static Vector3 WrapStartRotation(Vector3 rotation, Vector3 last, Vector3 first)
        {
            // Engine.Mover.InterpolateTo shifts the starting angle by a whole turn.
            // Pitch and roll are reflected when converting the serialized rotator to Unity.
            for (int axis = 0; axis < 3; axis++)
            {
                float basis = axis == 1 ? 1f : -1f;
                float from = last[axis] * basis;
                float to = first[axis] * basis;
                if ((from < 0f) == (to < 0f))
                {
                    if (to < from) rotation[axis] -= 360f * basis;
                }
                else if (Mathf.Abs(to) < Mathf.Abs(from) && rotation[axis] != 0f)
                    rotation[axis] -= 360f * Mathf.Sign(rotation[axis]);
            }
            return rotation;
        }
    }
}


