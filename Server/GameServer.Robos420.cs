using Jandirus.Core.Stats;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-17, o pedido 420) A rodada vai e volta no pacote da tecla. O numero continua de onde parou
	// mesmo depois que o jogador sai da sala, para uma resposta em transito nao acertar outra sessao.
	private int _rodada420;
	private sealed class Robos420(ServerPlayer aluno, Sala417 sala, long agora)
	{
		public readonly ServerPlayer Aluno = aluno;
		public readonly string Pessoa = aluno.Assinatura;
		public readonly Sala417 Sala = sala;
		public readonly string Chave = $"{sala.Zona}/{sala.X}/{sala.Y}";
		public long Fim = agora + TreinoFocado.DuracaoDosRobosMs;
		public long Abre, Rever;
		public int Rodada, Pausa;
		public int Versao, X, Y;
	}

	private static bool Ligada420(ServerPlayer p, Sala417 s) =>
		s.Funcao == 2 && s.Zona == p.Zone.Hash && s.Gravidade420 is { Grav: > 0 } g && p.Ficha.gravmult + 0.001 >= g.Grav;

	private bool RobosValendo420(ServerPlayer p, Robos420 r, long agora)
	{
		if (agora >= r.Fim || p != r.Aluno || p.Ficha.dead || p.Ficha.KO || p.Ficha.DemaisPraTreinar() || !Ligada420(p, r.Sala)
			|| p.Assinatura != r.Pessoa) return false;
		// (2026-12-17, o pedido 420) A Capital nao tem paredes na lista de bases.
		if (NaveGrande.EhInterior(p.Zone, out _)) return CamaraNoConves420(p) == r.Sala && !CorpoEmprestado417(p);
		if (!_m412.Aventuras.Pessoas.TryGetValue(r.Pessoa, out var pessoa)
			|| pessoa.Campo.Salas.GetValueOrDefault(r.Chave) != r.Sala || !_bases.TryGetValue(p.Zone.Hash, out var casa)) return false;

		// (2026-12-17, o pedido 420) O contorno pode ter 144 tiles. So percorre de novo se o aluno saiu do tile, mexeram na base ou venceu a revisao.
		int x = (int)p.Pos.X / 32, y = (int)(p.Pos.Y + MoveRules.FeetOffsetY) / 32;
		if (agora < r.Rever && r.Versao == casa.Versao && r.X == x && r.Y == y) return true;
		if (NoComodo417(p, pessoa.Campo) != r.Sala || CorpoEmprestado417(p)) return false;
		r.X = x;
		r.Y = y;
		r.Versao = casa.Versao;
		r.Rever = agora + 250;
		return true;
	}

	private void TreinoDaSala420(ServerPlayer p, Sala417 s, string cmd, Tela412 t, Func<string, string> acao)
	{
		if (_foco.TryGetValue(p.Id, out var emCurso) && emCurso.Robos != null)
		{
			t.Linha("Treino com robôs em andamento. Pressione T para parar.");
			return;
		}
		if (!Ligada420(p, s))
		{
			t.Linha("Ative a gravidade da câmara para treinar com os robôs.");
			return;
		}
		t.Linha("WASD para desviar. Errar custa vigor e reduz o bônus de treino. T para parar.");
		string oferta = acao("robos");
		t.Botao(oferta, "Treinar com três robôs por até 5 minutos");
		if (cmd != oferta) return;
		long agora = NowMs();
		var robos = new Robos420(p, s, agora);
		if (p.Ficha.DemaisPraTreinar())
		{
			Avisar(p, "Baixe o peso ou a gravidade antes de treinar com os robôs.");
			return;
		}
		if (!RobosValendo420(p, robos, agora)) return;
		DefinirAtividade(p, Protocol.Activity.Treinando);
		if (!p.Ficha.train) return;
		var sessao = new SessaoFocada { Robos = robos };
		_foco[p.Id] = sessao;
		NovaLetra(p, sessao, veredito: 0);
		MandarFoco(p, sessao);
	}

	private void PararRobos420(ServerPlayer p, SessaoFocada s)
	{
		SoltarFocado(p, avisar: true);
		if (s.Robos?.Aluno != p || !p.Ficha.train) return;
		p.Ficha.train = false;
		SoltarAAncoraDaAtividade(p, avisarOCliente: true);
	}
}
