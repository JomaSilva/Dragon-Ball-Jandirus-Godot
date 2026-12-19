#if DEBUG
using Jandirus.Core.Magic;
using Jandirus.Core.Skills;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 417) Estas invocacoes existem somente durante a montagem dos menus. Nenhuma esfera entra no mundo.
	internal MenuDoDragao FotoDragaoTreino417(int id, bool namek)
	{
		var jogador = _players[id];
		var set = new SetDeEsferas {
			Id = namek ? Esferas.IdDoSetEterno : 987, Eterno = namek,
			Poder = namek ? Esferas.PoderDoEterno : 100_000, Desejos = namek ? Esferas.DesejosDoEterno : 1,
			NomeDoDragao = namek ? "PORUNGA" : Esferas.NomeDoShenlong,
			TituloDoDragao = namek ? "O DRAGÃO DOS SONHOS" : "O DRAGÃO ETERNO"
		};
		set.PorZona(ZoneKey.Premade(namek ? "Namek" : "Earth"));
		var mapa = MenuDoDragaoComum(jogador, set, new Invocacao { Set = set.Id, Invocador = id, Onde = jogador.Pos, ExpiraEm = TempoDoMundo + 120 });
		PorNaOrdemDaJanela(mapa);
		mapa.Abrir = true;
		return mapa;
	}

	// (2026-12-16, o pedido 417) Gera os mesmos botoes de producao em duas fichas descartaveis, sem processar pedidos nem salvar.
	internal Quadro412 FotoPactoTreino417(int id, bool pacto, bool magia)
	{
		var vivo = _players[id];
		ServerPlayer Aluno(int numero, string nome) => new() {
			Id = numero, Conta = "palco417_" + nome, Name = nome, Slot = 0, Peer = vivo.Peer, Race = "Human",
			Zone = vivo.Zone, Pos = vivo.Pos + new Vec2(8 * ZoneCollision.TileSize, 0),
			Ficha = new Fighter {
				Race = "Human", Class = "Normal", BP = 100_000, bpConquistado417 = 90_000,
				atividade417 = 4 * 3600, preparo417 = 3 * 3600, Emagiskill = 4, hiddenpotential = 2000,
				agua417 = true, guru417 = true, terra417 = true, porunga417 = 2
			},
			Livro = new SkillBook()
		};
		var p = Aluno(-417001, "Nilo");
		var rival = Aluno(-417002, "Lina");
		p.Livro.Dar(Treino417.Despertar);
		p.Social.Conhecidos[rival.Assinatura] = new() { Familiaridade = 25 };
		rival.Social.Conhecidos[p.Assinatura] = new() { Familiaridade = 25 };
		long agora = NowMs();
		if (pacto)
		{
			MudarPar417(p, rival, "foto", agora);
			MudarPar417(rival, p, "foto", agora);
		}
		else
		{
			p.Proponente417 = rival.Id;
			p.ConviteRival417 = agora + 60_000;
			p.CodigoRival417 = "foto";
		}
		if (magia) p.ConfirmaMagia417 = agora + 30_000;
		var painel = new Tela412 { Quadro = new Quadro412 { Aba = "treino", Zona = vivo.Zone.Hash, Nonce = -417 } };
		_players.Add(rival.Id, rival);
		try
		{
			LinhasTreino417(p, (acao, texto) =>
			{
				if (acao.Length == 0) painel.Linha(texto);
				else painel.Botao(acao, texto);
			});
			string esperado = magia ? "treino:confirmar" : pacto ? "treino:romper" : "treino:aceitar:foto";
			if (!painel.Acoes.Contains(esperado)) throw new InvalidOperationException("Opcao de treino ausente: " + esperado);
			return painel.Quadro;
		}
		finally { _players.Remove(rival.Id); }
	}
}
#endif
