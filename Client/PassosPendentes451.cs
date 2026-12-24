using Jandirus.Core.World;

namespace Jandirus.Client;

// (2026-12-19, o pedido 451) O servidor corrige uma posicao de quando saiu o pacote. O que o jogador andou
// depois disso inclui ate os quadros ainda nao enviados. Guardamos apenas deslocamentos, nunca acoes ou posicoes
// impostas pelo servidor. Assim uma segunda correcao parte da sua propria origem e nao soma o primeiro ajuste.
internal sealed class PassosPendentes451
{
	private readonly record struct Registro(uint Seq, Vec2 Passo, long Quando);
	private readonly Registro[] _fila = new Registro[256];
	private int _inicio, _quantos;
	private ZoneCollision? _mapa;
	private ModoDeTravessia _modo;
	private bool _planeta;

	internal void Limpar()
	{
		_inicio = _quantos = 0;
		_mapa = null;
	}

	private void Guardar(Registro r)
	{
		_fila[(_inicio + _quantos) % _fila.Length] = r;
		if (_quantos < _fila.Length) _quantos++;
		else _inicio = (_inicio + 1) % _fila.Length;
	}

	private bool MesmoLugar(ZoneCollision? mapa, ModoDeTravessia modo, bool planeta)
		=> mapa == _mapa && modo == _modo && planeta == _planeta;

	internal void Andar(Vec2 passo, ZoneCollision? mapa, ModoDeTravessia modo, bool planeta)
	{
		if (!MesmoLugar(mapa, modo, planeta))
		{
			Limpar();
			(_mapa, _modo, _planeta) = (mapa, modo, planeta);
		}
		if (passo.LengthSquared > 0) Guardar(new Registro(0, passo, 0));
	}

	internal void Enviar(uint seq)
	{
		if (seq == 0) Limpar();
		else Guardar(new Registro(seq, default, Environment.TickCount64));
	}

	internal Vec2 Corrigir(uint seq, Vec2 pos, ZoneCollision? mapa, ModoDeTravessia modo, bool planeta, Vizinhanca vizinhos = default)
	{
		// Sem a origem exata ou com mais de meio segundo de atraso, prevalece a posicao do servidor.
		if (seq == 0 || !MesmoLugar(mapa, modo, planeta)) { Limpar(); return pos; }
		while (_quantos > 0)
		{
			Registro r = _fila[_inicio];
			_inicio = (_inicio + 1) % _fila.Length;
			_quantos--;
			if (r.Seq != seq) continue;
			if (Environment.TickCount64 - r.Quando > 500) { Limpar(); return pos; }

			// Cada trecho precisa caber no mapa atual a partir da origem corrigida. Verificar so a ponta
			// deixaria um passo longo pular um muro. No planeta, testamos antes de normalizar a coordenada.
			for (int i = 0; i < _quantos; i++)
			{
				Registro p = _fila[(_inicio + i) % _fila.Length];
				if (p.Seq != 0) continue;
				Vec2 destino = pos + p.Passo;
				if ((mapa != null && MoveRules.PathOccupied(mapa, pos, destino, modo, planeta)) || vizinhos.Barra(pos, destino, modo) != 0)
				{
					Limpar();
					return pos;
				}
				pos = planeta && mapa != null ? MoveRules.NoPlaneta447(mapa, destino) : destino;
			}
			return pos;
		}
		return pos;
	}
}
