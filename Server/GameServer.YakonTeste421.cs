using Jandirus.Core.Forms;
using Jandirus.Core.World;

namespace Jandirus.Server;

public partial class GameServer
{
	// (2026-12-17, o pedido 421) O mesmo tique da luta com relogio controlado. O jogador veio pela rede da bancada do Babidi.
	private void ProvarDreno421(ServerPlayer pl)
	{
		AfirmarBab("Y1. Os degraus comecam em 2 e 5. A explosao exige mais de 6 vezes o BP do Yakon",
			Sobrecarga421(6e9 - 1, 3e9) == (0, 0) && Sobrecarga421(6e9, 3e9) == (10, 3)
			&& Sobrecarga421(15e9 - 1, 3e9) == (10, 3) && Sobrecarga421(15e9, 3e9) == (50, 10)
			&& Sobrecarga421(18e9, 3e9) == (50, 10) && Sobrecarga421(18e9 + 1, 3e9) == (100, 0)
			&& Sobrecarga421(1e9, 0) == (0, 0) && Sobrecarga421(double.NaN, 3e9) == (0, 0));
		ZerarBab();
		const int t = ZoneCollision.TileSize;
		var terra = ZoneKey.Premade("Earth");
		var mapa = MapaDaZonaOuCatalogo(terra);
		if (mapa == null || ClareiraLongeBab(mapa, pl.Pos, 20) is not { } lugar || NascerNpc("yakon", terra, lugar, 421001) is not { } y)
		{
			AfirmarBab("Y2. O chefe nasce numa clareira", false);
			return;
		}

		var f = pl.Ficha;
		var guardado = (f.expressedBP, f.MaxKi, f.Ki, f.KO, f.HP, pl.Combate.Carencia, pl.Combate.EmCombate, pl.Karma);
		var lugarGuardado = (pl.Zone, pl.Pos, pl.Moving, pl.PosVemDoCliente, pl.PosMs, pl.Facing);
		var cenaGuardada = (pl.Forma, pl.Carregando, pl.CenaSegundos, pl.FormaSegundos, pl.CenaAvisada);
		try
		{
			PorOJogadorBab(pl, y.Pos + new Vec2(t, 0));
			Vec2 perto = pl.Pos;
			pl.Forma = new EstadoDeForma();
			pl.CenaSegundos = pl.FormaSegundos = 0;
			pl.Carregando = f.KO = false;
			pl.Combate.EmCombate = pl.Combate.Carencia = y.Combate.Carencia = 0;
			f.MaxKi = f.Ki = 200;
			y.Ficha.Ki = 0;
			y.Ficha.MaxKi = 100;
			y.Ficha.expressedBP = 3e9;
			f.expressedBP = 21e9;
			// (2026-12-17, o pedido 421) O mesmo ramo do chefe de replay, sem deslocamento, soco ou perseguicao.
			var origem421 = y.Pos;
			y.DonoDoClone = pl.Id;
			y.Moving = true;
			TicarUmCorpo(y, 1.0 / 30, 1.0 / 30);
			bool mirou = _drenos421.TryGetValue(y, out var dreno421) && dreno421.Alvo == pl;
			AfirmarBab("Y9. Na repeticao Yakon so vira para a presa e prepara a succao",
				mirou && !y.Moving && (y.Pos - origem421).LengthSquared == 0 && y.Facing == Facing.East && y.AtaqueAte == 0);
			y.DonoDoClone = 0;
			_drenos421.Remove(y);
			// (2026-12-17, o pedido 422) O soco, a explosao externa e o golpe de misericordia nao abrem atalhos.
			var c422 = y.Combate;
			bool golpe422 = c422.Ferir(c422.Corpo.Partes[0], 1e9, true);
			bool explosao422 = c422.Ferir(c422.Corpo.Partes[0], 1e9, true, doMundo: true);
			c422.Nocautear(5, porVital: true);
			AfirmarBab("Y422.1. Nem ataques, ambiente, nocaute ou execucao tiram vida do Yakon",
				!golpe422 && !explosao422 && !y.Ficha.KO && !c422.Morrer() && c422.Corpo.Vida() == 100);
			// (2026-12-17, o pedido 422) Sem desvio de posicao nem dano direto de uma topada na parede.
			long antes422 = _arremessosFeitos;
			Arremessar(y, new Vec2(1, 0), f.expressedBP, 5);
			Espalhar(y, 10, letal: false);
			AfirmarBab("Y422.4. O empurrao nao move Yakon", _arremessosFeitos == antes422 && y.TiquesDeVoo == 0);
			AfirmarBab("Y422.5. O choque com outro corpo nao fere Yakon", y.Combate.Corpo.Vida() == 100);
			double hp = f.HP;
			long agora = 1000;
			void Passo(int ms = 100)
			{
				agora += ms;
				TicarDreno421(y, agora);
			}
			void Tiques(int n)
			{
				for (int i = 0; i < n && !y.Ficha.dead; i++) Passo();
			}

			// (2026-12-17, o pedido 421) Sair no ultimo instante e voltar. O novo segundo de aviso deve comecar do zero.
			Passo();
			Tiques(9);
			bool aviso = f.Ki == 200;
			pl.Pos = y.Pos + new Vec2(6 * t + 1, 0);
			Tiques(3);
			bool fugiu = f.Ki == 200;
			pl.Pos = perto;
			Passo();
			Tiques(10);
			AfirmarBab("Y2. Um segundo de aviso. Ao fugir e voltar, ganha outro segundo inteiro",
				aviso && fugiu && f.Ki == 200 && y.Ficha.Ki == 0, $"aviso {aviso}, saiu {fugiu}, Ki {f.Ki}");

			bool continuo = true;
			for (int i = 1; i <= 10 && !y.Ficha.dead; i++)
			{
				Passo();
				continuo &= f.Ki == 200 - 3 * i && y.Ficha.Ki == 3 * i;
			}
			bool porSegundo = f.Ki == 170 && y.Ficha.Ki == 30;
			Passo(600);
			AfirmarBab("Y3. A 7x sem C ou troca de forma drena 15% do maximo por segundo sem ferir ninguem. O atraso conta no maximo 250 ms",
				continuo && porSegundo && f.Ki == 162.5 && y.Ficha.Ki == 37.5 && hp == f.HP && y.Combate.Corpo.Vida() == 100 && y.Combate.Stun == 0,
				$"continuo {continuo}, Ki {f.Ki}, Ki do Yakon {y.Ficha.Ki}, vida {y.Combate.Corpo.Vida()}");

			f.Ki = 2;
			y.Ficha.Ki = 99;
			f.expressedBP = 6e9;
			pl.Carregando = true;
			Passo();
			AfirmarBab("Y4. C a 2x durante o dreno retira 10% e para por 3 s. Respeita o saldo e o espaco no chefe",
				f.Ki == 0 && y.Ficha.Ki == 100 && y.Combate.Corpo.Vida() == 90 && y.Combate.Stun == 3 && !y.Ficha.dead,
				$"Ki {f.Ki}, vida {y.Combate.Corpo.Vida()}, parado {y.Combate.Stun}");

			Tiques(30);
			y.Combate.Stun = 0;
			f.expressedBP = 21e9;
			Tiques(14);
			AfirmarBab("Y5. Sem Ki nao existe sobrecarga mesmo segurando C acima de 6x",
				f.Ki == 0 && !y.Ficha.dead && y.Combate.Corpo.Vida() == 90 && y.Combate.Stun == 0);

			pl.Carregando = false;
			f.Ki = 200;
			Tiques(12);
			double antes = f.Ki;
			pl.Combate.Carencia = 1;
			Tiques(13);
			AfirmarBab("Y6. Protecao no meio da succao interrompe o dreno",
				antes < 200 && f.Ki == antes && !y.Ficha.dead, $"Ki antes {antes}, depois {f.Ki}");

			pl.Combate.Carencia = 0;
			f.expressedBP = 18e9;
			pl.Carregando = true;
			Tiques(12);
			AfirmarBab("Y7. Exatamente 6x com C retira metade da vida maxima e atordoa por 10 s, sem explodir",
				f.Ki == antes - 3 && !y.Ficha.dead && y.Combate.Stun == 10 && y.Combate.Corpo.Vida() == 40,
				$"vida {y.Combate.Corpo.Vida()}, parado {y.Combate.Stun}, morto {y.Ficha.dead}");

			// (2026-12-17, o pedido 421) A cena solta C e protege o alvo. O primeiro passo de volta usa o novo BP e so os seus 100 ms.
			Tiques(100);
			y.Combate.Stun = 0;
			y.UltimoAgressor = 0;
			pl.Carregando = false;
			f.expressedBP = 3e9;
			f.Ki = 200;
			Tiques(12);
			bool naBase = pl.Forma.NaBase && f.Ki == 197;
			pl.Carregando = true;
			Passo();
			double naEntrada = f.Ki;
			pl.Forma.Entrar("ssj2");
			MarcarCena(pl, pl.Forma.Def, DegrauDeCena.Estreia);
			pl.Carregando = false;
			bool cena = NoMeioDaTransformacao(pl) && pl.Combate.IntocavelPara(y.Combate);
			Tiques((int)(pl.CenaSegundos * 10));
			bool protegido = f.Ki == naEntrada && !y.Ficha.dead;
			pl.CenaSegundos = pl.FormaSegundos = 0;
			f.expressedBP = 18e9 + 1;
			Passo();
			AfirmarBab("Y8. SSJ2 durante o dreno pausa a succao na cena. Sem C, um ponto acima de 6x mata e da credito ao jogador",
				naBase && naEntrada == 194 && cena && protegido && f.Ki == naEntrada - 3 && y.Ficha.dead && y.UltimoAgressor == pl.Id && hp == f.HP,
				$"base {naBase}, cena {cena}, protegido {protegido}, Ki {f.Ki}, morto {y.Ficha.dead}, credito {y.UltimoAgressor}");
			ProvarEscuro422(pl);
		}
		finally
		{
			if (_players.ContainsKey(y.Id)) RemoverNpc(y);
			if (!pl.Zone.Equals(lugarGuardado.Zone)) MoveToZone(pl.Id, lugarGuardado.Zone, lugarGuardado.Pos);
			(pl.Pos, pl.Moving, pl.PosVemDoCliente, pl.PosMs, pl.Facing) =
				(lugarGuardado.Pos, lugarGuardado.Moving, lugarGuardado.PosVemDoCliente, lugarGuardado.PosMs, lugarGuardado.Facing);
			(pl.Forma, pl.Carregando, pl.CenaSegundos, pl.FormaSegundos, pl.CenaAvisada) = cenaGuardada;
			(f.expressedBP, f.MaxKi, f.Ki, f.KO, f.HP, pl.Combate.Carencia, pl.Combate.EmCombate, pl.Karma) = guardado;
		}
	}

	// (2026-12-17, o pedido 422) A queda na bancada passa pela mesma sobrecarga da luta, dispensando a espera do efeito.
	private void DerrubarYakon422(ServerPlayer chefe, ServerPlayer quem)
	{
		var f = quem.Ficha;
		var antes = (f.Ki, f.MaxKi, f.expressedBP, quem.Carregando);
		try
		{
			f.Ki = f.MaxKi = 200;
			f.expressedBP = 7 * chefe.Ficha.expressedBP;
			quem.Carregando = true;
			SugarKi421(chefe, quem, .1, new Dreno421());
			_fim422 = 0;
			TickDasSagas();
		}
		finally { (f.Ki, f.MaxKi, f.expressedBP, quem.Carregando) = antes; }
	}

	private void ProvarEscuro422(ServerPlayer pl)
	{
		var z = Arenas422.Zona(true);
		var centro = Arenas422.Centro(true);
		if (MapaDaZonaOuCatalogo(z) == null || NascerNpc("yakon", z, centro, 422002) is not { } y)
		{
			AfirmarBab("Y422.2. Yakon nasce na escuridao", false);
			return;
		}
		var f = pl.Ficha;
		bool tinhaAura = pl.AuraDaCarga;
		try
		{
			_fila422.Add(pl);
			MoveToZone(pl.Id, z, y.Pos + new Vec2(3 * ZoneCollision.TileSize, 0));
			pl.Forma = new EstadoDeForma();
			y.Ficha.expressedBP = 3e9;
			f.expressedBP = 15e9;
			pl.Combate.Carencia = y.Combate.Carencia = 0;
			// (2026-12-17, o pedido 423) O servidor confirma a carga visivel, nao apenas o botao.
			pl.Carregando = pl.AuraDaCarga = true;
			f.MaxKi = f.Ki = 200;
			long ms = 1000;
			void Tiques(int vezes)
			{
				for (int i = 0; i < vezes && !y.Ficha.dead; i++) TicarDreno421(y, ms += 100);
			}
			Tiques(22);
			bool escuro = f.Ki == 200 && y.Combate.Corpo.Vida() == 100;
			pl.Carregando = pl.AuraDaCarga = false;
			pl.Forma.Entrar("ssj1");
			Tiques(22);
			bool quieto = f.Ki == 200 && !(_drenos421.TryGetValue(y, out var espera) && espera.Alvo != null);
			AfirmarBab("Y423.1. Transformado sem tocar no C nao atrai o Yakon", quieto);
			pl.Carregando = true;
			Tiques(12);
			AfirmarBab("Y423.2. Uma carga sem brilho tambem nao inicia o dreno", f.Ki == 200);
			pl.AuraDaCarga = true;
			Tiques(4);
			pl.Carregando = pl.AuraDaCarga = false;
			Tiques(8);
			AfirmarBab("Y422.2. C na base nao acende o dreno. C na forma atrai e a succao prossegue mesmo ao soltar a tecla",
				escuro && f.Ki == 197 && y.Combate.Corpo.Vida() == 100, $"escuro {escuro}, Ki {f.Ki}");
			pl.Carregando = pl.AuraDaCarga = true;
			Tiques(1);
			bool meio = y.Combate.Stun == 10 && y.Combate.Corpo.Vida() == 50 && !y.Ficha.dead;
			y.Combate.Stun = 0;
			Tiques(12);
			AfirmarBab("Y422.3. Duas sobrecargas de 50% tambem explodem o Yakon sem nocaute", meio && y.Ficha.dead && !y.Ficha.KO);
		}
		finally
		{
			pl.AuraDaCarga = tinhaAura;
			_fila422.Remove(pl);
			if (_players.ContainsKey(y.Id)) RemoverNpc(y);
		}
	}
}
