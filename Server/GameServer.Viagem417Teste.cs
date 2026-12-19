using Jandirus.Core.Items;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;
using System.Text.Json;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 417) Contraprovas sem mundo ligado. As duas copias no fio e no disco usam os formatos reais do jogo.
	private void TesteViagem417(Action<bool, string> ok)
	{
		string antigo = Teleporte.Escrever("ilha", "teste");
		ok(CatalogoDeObras.Aposentada417(Teleporte.Relogio) && CatalogoDeObras.Aposentada417(Teleporte.Telepad)
			&& CatalogoDeObras.Aposentada417(Teleporte.Anulador) && !CatalogoDeObras.Aposentada417(NaveGrande.Tipo)
			&& CatalogoDeItens.Get(antigo) is { } item && item.Id == antigo && item.AcoesDoItem.Length == 0,
			"viagem417 conserva a lembranca sem acoes ou vendas");

		var p = new ServerPlayer { Conta = "Teste417" };
		var outro = new ServerPlayer { Conta = "Visitante417" };
		var n = new Nave
		{
			Id = 83, Tipo = NaveGrande.Tipo, Armadura = 50, ArmaduraMax = 50, ErguidaEm = 100,
			Senha = "123", DonoConta = "teste417", LancaEm = 30, VoltaEm = 15, TemRumo = true
		};
		var r = new RegistroDeViagem417();
		MarcarVolta417(r, NaveGrande.ZonaDoInterior(n.Id), new Vec2(40, 70), n);
		bool antes = PedeCodigo417(n, false) && !PedeCodigo417(n, true) && CascoDaVolta417(r, n);
		PararCasco417(n);
		Entrada417(n, "visita", false);
		Nave copia = JsonSerializer.Deserialize<Nave>(JsonSerializer.Serialize(n, Opcoes412), Opcoes412)!;
		ok(antes && EmPane417(copia) && !PedeCodigo417(copia, false) && !CascoDaVolta417(r, copia)
			&& !copia.TemRumo && copia.LancaEm == 0 && copia.VoltaEm == 0 && copia.Invasores417.Contains("visita"),
			"viagem417 pane abre a porta e suspende rota e retorno");
		ok(PodeReparar417(p, n, n, 0) && !PodeReparar417(outro, n, n, 0) && !PodeReparar417(p, n, null, 0)
			&& !PodeReparar417(p, n, n, 1), "viagem417 so o dono presente repara o mesmo casco");
		copia.Armadura = copia.ArmaduraMax;
		Entrada417(copia, "visita", true);
		bool restaurada = PedeCodigo417(copia, false) && CascoDaVolta417(r, copia) && !copia.Invasores417.Contains("visita");
		copia.ErguidaEm++;
		ok(restaurada && !CascoDaVolta417(r, copia), "viagem417 id de nave reciclado nao herda o ponto");
		var terra = ZoneKey.Premade("Earth");
		var alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		var pod = new Nave { Id = 91, Tipo = "Spacepod", ErguidaEm = 300, DonoConta = p.Conta };
		pod.PorZona(terra);
		MarcarVolta417(r, terra, Vec2.Zero, pod);
		var unido = JsonSerializer.Deserialize<RegistroDeViagem417>(JsonSerializer.Serialize(r, Opcoes412), Opcoes412)!;
		bool pousada = NavePousada417(p, pod) && !NavePousada417(outro, pod) && CascoDaVolta417(unido, pod);
		pod.PilotoId = 9;
		bool bloqueiaVoo = !NavePousada417(p, pod);
		pod.PilotoId = 0;
		pod.PorZona(ZoneKey.Procedural(Yardrat.Nome, 1));
		pod.ErguidaEm++;
		ok(pousada && bloqueiaVoo && !NavePousada417(p, pod) && !CascoDaVolta417(unido, pod),
			"viagem417 pod pessoal exige pouso publico e identidade persistente");
		MarcarVolta417(r, terra, new Vec2(64, 96), null);
		r.Sistemas.Add(Endereco417(new SistemaId(-3, 12)));
		var volta = JsonSerializer.Deserialize<RegistroDeViagem417>(JsonSerializer.Serialize(r, Opcoes412), Opcoes412)!;
		ok(volta.Nave == 0 && volta.Zona().Equals(terra) && volta.X == 64 && volta.Y == 96 && volta.Sistemas.Contains("-3/12")
			&& PlanetaParaVoltar417(terra) && !PlanetaParaVoltar417(alem) && !PlanetaParaVoltar417(ZoneKey.Procedural(Yardrat.Nome, 1)),
			"viagem417 ponto planetario e visitas resistem ao relog");
		ok(BabaPode417(terra, true, false, true) && BabaPode417(alem, true, true, false) && !BabaPode417(alem, false, true, false)
			&& !BabaPode417(alem, true, false, false) && !BabaPode417(terra, true, true, false)
			&& GuiaDeViagem417(ZoneKey.Premade(Alem.ZonaDoCeu)) == KaiCeu417 && Interacoes.Interativo(KaiCeu417),
			"viagem417 Baba exige visitante vivo e o Kai atende no Ceu");
		var sistema = Sistemas.SistemaDeVampa;
		var porto = sistema.PortoDeEntrada;
		string endereco = Endereco417(SistemaId.De(porto));
		p.Viagens417.Sistemas.Add(endereco);
		bool precisaDeNav = !ComCartaEVisita417(p, porto);
		p.Viagens417.Sistemas.Clear();
		p.Mochila.Guardar(CatalogoDeItens.NavSystem);
		bool primeiraViagem = !ComCartaEVisita417(p, porto);
		p.Viagens417.Sistemas.Add(endereco);
		ok(precisaDeNav && primeiraViagem && ComCartaEVisita417(p, porto) && !ComCartaEVisita417(p, new Vec2(float.NaN, 0)),
			"viagem417 retorno exige Nav e visita pessoal ao sistema");
		ok(DestinoDoSistema417(sistema, sistema.PortoDeEntrada) && !DestinoDoSistema417(sistema, Sistemas.Vampa.Pos)
			&& VelocidadeDeRumo417(999, false) == 40 && Math.Abs(VelocidadeDeRumo417(40, true) - 48) < .01f
			&& NoCurso417(new Vec2(5, 0), new Vec2(8, 0)) && !NoCurso417(new Vec2(5, 0), new Vec2(-8, 0)),
			"viagem417 rota publica de retorno acelera no sentido correto");
		var a = new Vec2(-128, 0);
		var b = new Vec2(128, 0);
		ok(CruzaDisco417(a, b, Vec2.Zero, 110) && !CruzaDisco417(a, b, new Vec2(0, 111), 110)
			&& !CruzaDisco417(a, b, new Vec2(250, 0), 110), "viagem417 detecta disco entre amostras sem prolongar o segmento");
		var mundo = new PlanetaNoEspaco { Nome = "Earth", Premade = true };
		ok(new FiltroDeViagem417(1, 2, 1).Aceita(mundo, 1, 500) && !new FiltroDeViagem417(2, 2, 1).Aceita(mundo, 1, 500)
			&& !new FiltroDeViagem417(1, 3, 1).Aceita(mundo, 1, 500) && !new FiltroDeViagem417(0, 0, 0).Aceita(Sistemas.Vampa, 1, 500)
			&& !new FiltroDeViagem417(0, 0, 2).Aceita(new PlanetaNoEspaco { Nome = "Makyo_Star", Premade = true }, 1, 500),
			"viagem417 filtro combina tamanho gravidade e conteudo");
		var estado = new Vestes412 { Zona = terra.Hash };
		estado.Capitais417.Add(new(83, true, true, a, true, b));
		var w = new NetDataWriter();
		estado.Escrever(w);
		var lido = Vestes412.Ler(new NetDataReader(w.CopyData()));
		ok(lido.Zona == estado.Zona && lido.Capitais417.SequenceEqual(estado.Capitais417),
			"viagem417 pontuacao privada da nave viaja sem perda");
	}
}
