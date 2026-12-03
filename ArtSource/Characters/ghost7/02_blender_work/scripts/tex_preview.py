import bpy, sys, numpy as np
args = sys.argv[sys.argv.index('--')+1:]
src, out = args
bpy.ops.import_scene.fbx(filepath=src)
def save(arr, name):
    h,w,_=arr.shape
    im=bpy.data.images.new(name,w,h,alpha=True)
    im.pixels.foreach_set(np.ascontiguousarray(arr,dtype=np.float32).ravel())
    im.filepath_raw=out+'/'+name+'.png'; im.file_format='PNG'; im.save()
for im in bpy.data.images:
    w,h=im.size
    a=np.empty(w*h*4,np.float32); im.pixels.foreach_get(a); a=a.reshape(h,w,4)
    f=w//1024
    s=a.reshape(1024,f,1024,f,4).mean(axis=(1,3))
    np.save(out+'/'+im.name+'_1k.npy', s)
    print(im.name, 'mean', s[...,:3].reshape(-1,3).mean(0), 'min', a[...,:3].min(), 'max', a[...,:3].max())
    if im.name=='orm':
        for i,c in enumerate('RGB'):
            g=np.dstack([s[...,i]]*3+[np.ones_like(s[...,0])]); save(g,'prev_orm_'+c)
    else:
        save(s,'prev_'+im.name)
