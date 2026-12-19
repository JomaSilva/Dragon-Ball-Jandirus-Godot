using Jandirus.Core.Combat;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-17, o pedido 420) Uma sala fechada na memoria da bancada. O mapa, o livro e os blocos dos jogadores nao sao gravados.
	private void ProvarRobos420(ServerPlayer p)
	{
		p.Zone = ZoneKey.Premade("Earth");
		p.Conta = "bancada_robos420";
		p.Slot = 0;
		p.Ficha = CorpoDoFoco();
		p.Combate = new CombatState(p.Ficha);
		ulong z = p.Zone.Hash;
		var anterior = _bases.GetValueOrDefault(z);
		var livro = _m412;
		var ping = IdaEVoltaDeTeste;
		try
		{
			_m412 = new Livro412();
			var casa = _bases[z] = new BaseDaZona { Zona = p.Zone };
			for (int y = 10; y <= 14; y++)
				for (int x = 10; x <= 14; x++)
				{
					if (x != 10 && x != 14 && y != 10 && y != 14) continue;
					var classe = x == 12 && y == 14 ? ClasseDeBloco.Porta : ClasseDeBloco.Parede;
					casa.Celulas[(x, y)] = new BlocoDePe { X = x, Y = y, DonoConta = p.Conta, Def = new BlocoDef { Classe = classe } };
				}
			var campo = new GravidadeDaObra { Max = 100 };
			var sala = new Sala417 { Grau = 1, X = 12, Y = 12, Zona = z, Funcao = 2, Gravidade420 = campo };
			ViajanteDe412(p).Campo.Salas[$"{z}/12/12"] = sala;
			p.Pos = Centro417(sala);
			Fighter f = p.Ficha;
			f.Planetgrav = 1;
			f.GravMastered = 10;
			int Prazo(int g)
			{
				f.gravmult = g - 1;
				return TreinoFocado.PrazoDosRobos(f);
			}
			AfirmarFoco("ROBO420.1 a carga real encurta o prazo de 900 a 300 ms entre 1x e 4x",
				Prazo(5) == 900 && Prazo(10) == 900 && Prazo(20) == 700 && Prazo(25) == 600 && Prazo(40) == 300 && Prazo(41) == 300);

			void Pedir() => TreinoDaSala420(p, sala, "robos", new Tela412(), acao => acao);
			bool Parou() => !_foco.ContainsKey(p.Id) && !f.train;
			IdaEVoltaDeTeste = 0;
			Pedir();
			bool desligada = Parou();
			campo.Grav = f.gravmult = 40;
			Pedir();
			bool pesado = Parou();
			campo.Grav = f.gravmult = 19;
			long antes = NowMs();
			Pedir();
			if (!_foco.TryGetValue(p.Id, out var s) || s.Robos is not { } r)
			{
				AfirmarFoco("ROBO420.2 iniciou no comodo fechado", false);
				return;
			}
			int primeira = r.Rodada;
			Pedir();
			ComandoDeTreinoFocado(p, "focado", "treino");
			AfirmarFoco("ROBO420.2 so liga na sala ativa e suportavel, cinco minutos sem empilhar ou renovar",
				desligada && pesado && _foco[p.Id] == s && primeira > 0 && r.Rodada == primeira && r.Pausa == 0 && f.train
				&& s.Prazo - r.Abre == 700 && r.Fim >= antes + 300000 && r.Fim <= NowMs() + 300000);

			double vida = f.HP, bp = f.BP;
			TeclaDoTreinoFocado(p, s.Letra);
			TeclaDoTreinoFocado(p, 'X', primeira);
			bool semEco = s.Acertos == 0 && r.Rodada == primeira && f.stamina == 100;
			f.GravMastered = 5;
			TeclaDoTreinoFocado(p, s.Letra, primeira);
			int segunda = r.Rodada;
			TeclaDoTreinoFocado(p, s.Letra, segunda);
			bool esperou = r.Pausa == 300 && s.Prazo - r.Abre == 300 && s.Acertos == 1 && r.Rodada == segunda;
			r.Abre = NowMs() - 1;
			TeclaDoTreinoFocado(p, s.Letra, primeira);
			AfirmarFoco("ROBO420.3 WASD apenas, rodada unica, sem tecla durante a esquiva nem pacote atrasado na nova letra",
				semEco && esperou && primeira != segunda && r.Rodada == segunda && s.Acertos == 1 && "WASD".Contains(s.Letra)
				&& Math.Abs(MultiplicadorDoTreinoFocado(p) - 1.1) < 1e-8);

			IdaEVoltaDeTeste = 250;
			r.Abre = NowMs() - 400;
			s.Prazo = NowMs() - 80;
			TeclaDoTreinoFocado(p, s.Letra, segunda);
			bool pingPago = s.Acertos == 2;
			IdaEVoltaDeTeste = 0;
			for (int i = 0; i < 9; i++)
			{
				r.Abre = NowMs() - 1;
				TeclaDoTreinoFocado(p, s.Letra, r.Rodada);
			}
			bool teto = s.Bonus == 2;
			r.Abre = NowMs() - 1;
			TeclaDoTreinoFocado(p, s.Letra == 'A' ? 'W' : 'A', r.Rodada);
			bool errou = s.Bonus == 1.5 && s.Acertos == 0 && f.stamina == 96;
			int velha = r.Rodada;
			r.Abre = NowMs() - 1000;
			s.Prazo = NowMs() - 500;
			TicarTreinoFocado();
			TeclaDoTreinoFocado(p, s.Letra, velha);
			AfirmarFoco("ROBO420.4 compensa ping, erro e expiracao tiram vigor e bonus uma vez, sem tirar vida nem pagar BP direto",
				pingPago && teto && errou && r.Rodada != velha && f.stamina == 92 && f.HP == vida && s.Bonus == 1 && f.BP == bp);

			r.Fim = NowMs();
			TicarTreinoFocado();
			bool fim = Parou();
			bool Reiniciar()
			{
				Pedir();
				return f.train && _foco.TryGetValue(p.Id, out var novo) && novo.Robos is { } outra && outra.Rodada != primeira;
			}
			bool reiniciou = Reiniciar();
			campo.Grav = 0;
			TicarTreinoFocado();
			bool semCampo = Parou();
			campo.Grav = 19;
			reiniciou &= Reiniciar();
			p.Pos += new Vec2(320, 0);
			TicarTreinoFocado();
			bool saiu = Parou();
			p.Pos = Centro417(sala);
			reiniciou &= Reiniciar();
			ComandoDeTreinoFocado(p, "focado", "parar");
			bool tecla = Parou();
			reiniciou &= Reiniciar();
			casa.Celulas.Remove((12, 14));
			casa.Versao++;
			TicarTreinoFocado();
			AfirmarFoco("ROBO420.5 encerra com tempo, maquina desligada, saida do aluno, T e abertura da parede",
				reiniciou && fim && semCampo && saiu && tecla && Parou());

			ComandoDeTreinoFocado(p, "focado", "treino");
			var normal = _foco[p.Id];
			TeclaDoTreinoFocado(p, normal.Letra, primeira);
			bool rejeitou = normal.Acertos == 0;
			TeclaDoTreinoFocado(p, normal.Letra);
			AfirmarFoco("ROBO420.6 o T comum continua sem rodada e com o prazo fixo",
				rejeitou && normal.Robos == null && normal.Acertos == 1 && normal.Prazo > NowMs() + 700);
		}
		finally
		{
			_foco.Remove(p.Id);
			IdaEVoltaDeTeste = ping;
			if (anterior == null) _bases.Remove(z);
			else _bases[z] = anterior;
			_m412 = livro;
		}
	}
}
