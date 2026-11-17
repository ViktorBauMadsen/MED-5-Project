# Blender (headless) half of MED5 > Optimize Heavy Models (Quest). Called by QuestModelOptimizer.cs:
#   blender.exe --background --factory-startup --python Tools/decimate_meshes.py -- <work dir>
# For every <id>.in.bin in the work dir (written by Unity, in Unity's own local mesh space, so no axis/unit
# conversion happens anywhere), it reduces the triangle count to the target and writes <id>.out.bin.
# Positions stay in the same space (same size/place); UVs are interpolated; the original normals are
# transferred onto the reduced mesh so the shading looks the same.
#
# <id>.in.bin  (little endian): int32 targetTris, int32 vertexCount, int32 hasUV, int32 subCount,
#              per sub: int32 indexCount, int32[indexCount]; float32[v*3] positions; float32[v*3] normals;
#              float32[v*2] uv (if hasUV)
# <id>.out.bin: int32 triCount, then per triangle: int32 subMesh, 3 x (float32 pos[3], normal[3], uv[2])
import bpy, sys, os, struct, time
import numpy as np


def read_input(path):
    with open(path, 'rb') as f:
        target, vcount, has_uv, subs = struct.unpack('<4i', f.read(16))
        tris, mats = [], []
        for s in range(subs):
            (n,) = struct.unpack('<i', f.read(4))
            idx = np.frombuffer(f.read(4 * n), dtype='<i4').reshape(-1, 3)
            tris.append(idx)
            mats.append(np.full(len(idx), s, dtype=np.int32))
        pos = np.frombuffer(f.read(12 * vcount), dtype='<f4').reshape(-1, 3)
        nrm = np.frombuffer(f.read(12 * vcount), dtype='<f4').reshape(-1, 3)
        uv = np.frombuffer(f.read(8 * vcount), dtype='<f4').reshape(-1, 2) if has_uv else np.zeros((vcount, 2), np.float32)
    return target, np.concatenate(tris), np.concatenate(mats), pos, nrm, uv


def build_object(name, tris, mats, pos, nrm, uv):
    # Unity splits vertices at UV seams / hard edges. Weld identical positions so the surface is one
    # connected piece (otherwise decimation tears holes at the seams); UVs + normals stay per corner.
    upos, weld = np.unique(pos, axis=0, return_inverse=True)
    weld = weld.reshape(-1)
    faces = weld[tris]
    ok = (faces[:, 0] != faces[:, 1]) & (faces[:, 1] != faces[:, 2]) & (faces[:, 0] != faces[:, 2])
    faces, tris, mats = faces[ok], tris[ok], mats[ok]

    me = bpy.data.meshes.new(name)
    me.vertices.add(len(upos))
    me.vertices.foreach_set('co', upos.astype(np.float32).ravel())
    me.loops.add(faces.size)
    me.loops.foreach_set('vertex_index', faces.astype(np.int32).ravel())
    me.polygons.add(len(faces))
    me.polygons.foreach_set('loop_start', np.arange(0, faces.size, 3, dtype=np.int32))
    me.polygons.foreach_set('material_index', mats.astype(np.int32))
    for _ in range(int(mats.max()) + 1):
        me.materials.append(None)
    me.update(calc_edges=True)
    uvl = me.uv_layers.new(name='UVMap')
    uvl.data.foreach_set('uv', uv[tris].astype(np.float32).ravel())
    me.normals_split_custom_set(nrm[tris].reshape(-1, 3).tolist())
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def apply_modifier(ob, mod):
    with bpy.context.temp_override(object=ob, active_object=ob, selected_objects=[ob], selected_editable_objects=[ob]):
        bpy.ops.object.modifier_apply(modifier=mod.name)


def process(work, name):
    t0 = time.time()
    target, tris, mats, pos, nrm, uv = read_input(os.path.join(work, name + '.in.bin'))
    src = build_object(name + '_src', tris, mats, pos, nrm, uv)
    low = src.copy()
    low.data = src.data.copy()
    bpy.context.scene.collection.objects.link(low)

    ratio = min(1.0, target / max(1, len(low.data.polygons)))
    dec = low.modifiers.new('Decimate', 'DECIMATE')
    dec.decimate_type = 'COLLAPSE'
    dec.ratio = ratio
    dec.use_collapse_triangulate = True
    apply_modifier(low, dec)

    # Copy the original shading (normals) onto the reduced surface.
    dt = low.modifiers.new('Normals', 'DATA_TRANSFER')
    dt.object = src
    dt.use_loop_data = True
    dt.data_types_loops = {'CUSTOM_NORMAL'}
    dt.loop_mapping = 'POLYINTERP_NEAREST'
    apply_modifier(low, dt)

    me = low.data
    me.calc_loop_triangles()
    lt = me.loop_triangles
    n = len(lt)
    loops = np.empty(n * 3, np.int32); lt.foreach_get('loops', loops)
    verts = np.empty(n * 3, np.int32); lt.foreach_get('vertices', verts)
    mat = np.empty(n, np.int32); lt.foreach_get('material_index', mat)
    co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get('co', co)
    cn = np.empty(len(me.loops) * 3, np.float32); me.corner_normals.foreach_get('vector', cn)
    uvs = np.empty(len(me.loops) * 2, np.float32); me.uv_layers[0].data.foreach_get('uv', uvs)
    co, cn, uvs = co.reshape(-1, 3), cn.reshape(-1, 3), uvs.reshape(-1, 2)

    corner = np.concatenate([co[verts], cn[loops], uvs[loops]], axis=1).astype('<f4').reshape(n, 3 * 8)
    with open(os.path.join(work, name + '.out.bin'), 'wb') as f:
        f.write(struct.pack('<i', n))
        rec = np.zeros(n, dtype=[('m', '<i4'), ('c', '<f4', (24,))])
        rec['m'] = mat
        rec['c'] = corner
        f.write(rec.tobytes())

    print(f'[decimate] {name}: {len(tris)} -> {n} tris ({time.time() - t0:.1f} s)', flush=True)
    for ob in (src, low):
        m = ob.data
        bpy.data.objects.remove(ob)
        bpy.data.meshes.remove(m)


def main():
    work = sys.argv[sys.argv.index('--') + 1]
    names = sorted(f[:-7] for f in os.listdir(work) if f.endswith('.in.bin'))
    for name in names:
        try:
            process(work, name)
        except Exception as e:
            print(f'[decimate] FAILED {name}: {e!r}', flush=True)


main()
