using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Hp2.Geometry
{
    // Share transformed coordinates between visual and collision assembly.
    internal sealed class ParallelGeometry
    {
        static readonly ConditionalWeakTable<BspWorld,ParallelGeometry> cache=new();
        internal readonly Vector3[] positions,normals;
        internal static ParallelGeometry Get(BspWorld world)=>cache.GetValue(world,b=>new ParallelGeometry(b));

        [BurstCompile(FloatMode=FloatMode.Strict)]
        struct Convert : IJobParallelFor
        {
            [ReadOnly] public NativeArray<BspVector> input;
            [WriteOnly] public NativeArray<Vector3> output;
            public bool normal;
            public void Execute(int i)
            {
                var v=input[i];
                var p=new Vector3(v.Y,v.Z,v.X);
                output[i]=normal?p.normalized:p*.0254f;
            }
        }

        ParallelGeometry(BspWorld world)
        {
            using var p=new NativeArray<BspVector>(world.Points,Allocator.TempJob);
            using var n=new NativeArray<BspVector>(world.Vectors,Allocator.TempJob);
            using var result=new NativeArray<Vector3>(p.Length,Allocator.TempJob);
            using var directions=new NativeArray<Vector3>(n.Length,Allocator.TempJob);
            var first=new Convert{input=p,output=result}.Schedule(p.Length,128);
            var second=new Convert{input=n,output=directions,normal=true}.Schedule(n.Length,128);
            JobHandle.CombineDependencies(first,second).Complete();
            positions=result.ToArray();
            normals=directions.ToArray();
            Hp2.Player.PerfStats.Hit(Hp2.Player.PlayerSettings.Feature.GeometryJobs);
        }
    }
}
