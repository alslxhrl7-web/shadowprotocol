# 셰이더 노드 수식 도우미: 파이썬 연산자로 Math/VectorMath 노드를 만든다
import bpy, math
class NE:
    nt = None
    def __init__(s, sock, vec=False): s.sock = sock; s.vec = vec
    @staticmethod
    def setup(nt): NE.nt = nt
    @staticmethod
    def _n(t, **kw):
        n = NE.nt.nodes.new(t)
        for k, v in kw.items(): setattr(n, k, v)
        return n
    @staticmethod
    def _in(sock, v):
        if isinstance(v, NE): NE.nt.links.new(v.sock, sock)
        elif isinstance(v, (tuple, list)): sock.default_value = v
        else: sock.default_value = v
    @staticmethod
    def const(v): return v
    def _f(op, a, b=None, c=None):
        n = NE._n('ShaderNodeMath', operation=op)
        for i, v in enumerate((a, b, c)):
            if v is not None: NE._in(n.inputs[i], v)
        return NE(n.outputs[0])
    def _v(op, a, b=None, sc=None, out=0):
        n = NE._n('ShaderNodeVectorMath', operation=op)
        for i, v in enumerate((a, b)):
            if v is not None: NE._in(n.inputs[i], v)
        if sc is not None: NE._in(n.inputs[3], sc)
        o = n.outputs[1] if out == 1 else n.outputs[0]
        return NE(o, vec=(out == 0))
    def __add__(s, o): return NE._v('ADD', s, o) if s.vec else NE._f('ADD', s, o)
    def __radd__(s, o): return s + o
    def __sub__(s, o): return NE._v('SUBTRACT', s, o) if s.vec else NE._f('SUBTRACT', s, o)
    def __rsub__(s, o): return NE._f('SUBTRACT', o, s)
    def __mul__(s, o):
        if s.vec and not (isinstance(o, NE) and o.vec): return NE._v('SCALE', s, None, sc=o)
        return NE._f('MULTIPLY', s, o)
    def __rmul__(s, o): return s * o
    def __truediv__(s, o): return NE._f('DIVIDE', s, o)
    def __neg__(s): return s * -1.0
def dot(a, b): return NE._v('DOT_PRODUCT', a, b, out=1)
def length(a): return NE._v('LENGTH', a, out=1)
def fabs(a): return NE._f('ABSOLUTE', a)
def fmax(a, b): return NE._f('MAXIMUM', a, b)
def fmin(a, b): return NE._f('MINIMUM', a, b)
def fpow(a, b): return NE._f('POWER', a, b)
def atan2(y, x): return NE._f('ARCTAN2', y, x)
def wrap_pi(a): return NE._f('WRAP', a, -math.pi, math.pi)
def sign(a): return NE._f('SIGN', a)
def clamp01(a): return NE._f('MAXIMUM', NE._f('MINIMUM', a, 1.0), 0.0)
def smooth(a, e0, e1):
    n = NE._n('ShaderNodeMapRange', interpolation_type='SMOOTHSTEP', clamp=True)
    NE._in(n.inputs['Value'], a); n.inputs['From Min'].default_value = e0; n.inputs['From Max'].default_value = e1
    n.inputs['To Min'].default_value = 0.0; n.inputs['To Max'].default_value = 1.0
    return NE(n.outputs['Result'])
def sep(v):
    n = NE._n('ShaderNodeSeparateXYZ'); NE._in(n.inputs[0], v); return NE(n.outputs[0]), NE(n.outputs[1]), NE(n.outputs[2])
def vconst(v):
    n = NE._n('ShaderNodeCombineXYZ'); n.inputs[0].default_value, n.inputs[1].default_value, n.inputs[2].default_value = v; return NE(n.outputs[0], vec=True)
