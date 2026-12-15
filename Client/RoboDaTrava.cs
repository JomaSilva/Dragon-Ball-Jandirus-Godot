using Godot;
using Jandirus.Core.World;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DA TRAVA DE ALVO (`--diagtrava`, 2026-10-17). O dono: *"adicione um botao q ao apertar vc da lock in no player ou npc
/// mais perto de vc, bom pra enfrentar boss q se move mt"*.
///
/// Roda com `--host` (o servidor e deste processo), headless, no campo aberto da bancada (`--campoteste`) e sem fauna. Tres corpos
/// de pe nascem ao lado do host pelo gancho da foto dos corpos -- a 5, 3,5 e 2 tiles, nesta ordem --, e a TECLA e apertada de
/// verdade: `Input.ActionPress` da acao `travar_alvo`, lida pelo `LocalPlayer` no MESMO quadro (o robo processa antes dele, a
/// licao do `RoboDeVoo`). O alvo e conferido nas duas pontas: o `GameClient.AlvoId` e o do servidor.
///
///   1. a tecla de fabrica e o L, e ela esta no `InputMap`;
///   2. o 1o toque trava no MAIS PERTO; o 2o, no seguinte; o 3o, no mais longe; o 4o da a volta;
///   3. o mais perto MORRE (o cadaver fica deitado no lugar, com outro id): o toque pula o caido e trava no de pe mais perto;
///   4. CONTRA-EXEMPLO (`World.TravaDoMaisLongeDeTeste`): com a fila ao contrario, o primeiro toque pega o mais longe.
///   5. (2026-12-11, o pedido 368) O L DUAS VEZES RAPIDO SOLTA O ALVO: com o mais longe travado, dois toques em quadros seguidos (o 2o
///      solta a tecla e a aperta de novo no mesmo quadro, antes do corpo ler) deixam o cliente e o servidor sem alvo, tiram o anel do chao
///      e o chat diz "alvo solto."; o 3o toque rapido e um toque novo (trava de novo); e o CONTRA-EXEMPLO
///      (`LocalPlayer.DuploLNaoSoltaDeTeste`): com o 2o toque que nao solta, o alvo passa pro seguinte e fica. Dois toques em quadros
///      seguidos ficam a UM quadro um do outro (o Godot corta o quadro em 8 passos de fisica: o delta de um quadro nao passa de 0,15 s
///      a 60 Hz), dentro da janela de 0,3 s (`LocalPlayer.JanelaDoDuploL`); os toques simples de cima vem a 0,4 s um do outro
///      (`Esperou`), fora dela. E A CENA SEM QUEM PASSA: o povo da Terra anda, e um passante a menos de 5 tiles mudaria a fila da
///      trava no meio das reguas -- antes dos tres corpos a fila do povoamento acaba e o povo sai da zona inteira (`PalcoC_SemPovo`), e
///      a PRECONDICAO do fim cobra a fila vazia na limpeza e ninguem de fora a menos de 6 tiles em quadro nenhum.
///
///     Godot --path . --headless --host --rede 8447 --campoteste 8 --semfauna --diagtrava --raca Human --conta bancada_dtrava --nome Travador
/// </summary>
public partial class RoboDaTrava : Node
{
	private readonly List<string> _linhas = [];
	private readonly List<string> _falhas = [];
	private bool _acabou, _soltar;
	private int _passo;
	private double _t, _espera;
	private int _longe, _meio, _perto, _obrasAntes = -1;
	private double _entreOsToques;   // (2026-12-11, o pedido 368) o delta entre os dois toques rapidos no L
	private long _chatAntes;         // (2026-12-11, o pedido 368) as linhas que o chat ja tinha antes do L duplo
	// (2026-12-11, o pedido 368) o povo: a fila do povoamento na hora da limpeza, quantos sairam da zona, e o maior numero de corpos de
	// fora a menos de 6 tiles num quadro so
	private int _porNascer = -1, _sairam, _fora;

	/// <summary>ANTES do `LocalPlayer` no quadro: o `IsActionJustPressed` so vale no quadro do aperto, e um robo que processa
	/// depois do corpo aperta uma tecla que ninguem le (ver `RoboDeVoo`).</summary>
	public override void _Ready() => ProcessPriority = -100;

	private void Conferir(bool ok, string oque)
	{
		_linhas.Add((ok ? "  ok    " : "  FALHA ") + oque);
		if (!ok) _falhas.Add(oque);
	}

	private void Passar() { _passo++; _t = 0; }

	private void Apertar()
	{
		Input.ActionPress(Teclas.NomeNoMotor("travar_alvo"));
		_soltar = true;
	}

	/// <summary>O pacote do alvo vai pelo fio ate o servidor deste processo: um pouco de folga antes de perguntar pra ele.</summary>
	private bool Esperou() => _t >= 0.4;

	private void ConferirAlvo(GameClient cli, Jandirus.Server.GameServer srv, int esperado, string oque)
	{
		int noServidor = srv.AlvoNaFotoDeCorpos(cli.LocalId);
		Conferir(cli.AlvoId == esperado && noServidor == esperado, $"{oque} (cliente {cli.AlvoId}, servidor {noServidor}, esperado {esperado})");
	}

	/// <summary>(2026-12-11, o pedido 368) Quantos dos tres corpos da bancada tem o anel do alvo aos pes (o `MarcaDeAlvo` que o
	/// `World.MarcarNaCena` poe e tira).</summary>
	private int Aneis(World mundo) =>
		new[] { _longe, _meio, _perto }.Count(id => mundo.CorpoDeTeste(id) is { } c && c.GetChildren().OfType<MarcaDeAlvo>().Any(m => !m.IsQueuedForDeletion()));

	public override void _Process(double delta)
	{
		if (_acabou) return;
		// A TECLA SOLTA NO QUADRO SEGUINTE ao aperto.
		if (_soltar) { Input.ActionRelease(Teclas.NomeNoMotor("travar_alvo")); _soltar = false; }
		if (GameClient.Instance is not { Connected: true, LocalId: > 0 } cli || World.Instancia is not { PosicaoLocalDeTeste: not null } mundo
			|| Jandirus.Server.GameServer.Instance is not Jandirus.Server.GameServer srv)
		{
			_espera += delta;
			if (_espera > 30) { Conferir(false, "em 30 s o cliente conectou, o mundo nasceu e o servidor esta neste processo"); Fechar(null); }
			return;
		}
		_t += delta;
		// (2026-12-11, o pedido 368) QUEM PASSA, MEDIDO EM TODO QUADRO depois dos tres corpos (o caso 0 mede o quadro em que eles
		// nascem): o maior numero de corpos de pe de fora a menos de 6 tiles -- o raio das reguas da trava (o mais longe e de 5). A
		// PRECONDICAO do caso 16 o cobra zerado.
		if (_passo >= 1) _fora = Math.Max(_fora, srv.OutrosPertoNaFotoDeCorpos(cli.LocalId, 6, _longe, _meio, _perto));
		const float T = ZoneCollision.TileSize;
		switch (_passo)
		{
			case 0:
				// (2026-12-11, o pedido 368) O MUNDO QUE NASCE SAI DA ZONA ANTES DOS TRES CORPOS. O servidor deste processo povoa o mundo
				// na partida, um cidadao por tique (os 468 do plano em uns 16 s), e o povo da Terra anda: um passante a menos de 5 tiles
				// mudaria a fila da trava no meio das reguas. A fila acaba (com prazo de 40 s) e o povo sai da zona inteira -- o
				// `PalcoC_SemPovo` da `--diagcena`, o mesmo do `--diagcparado`. A fauna ja esta desligada (`--semfauna`), e a manutencao
				// do povoamento so repoe o povo de 5 em 5 minutos. A PRECONDICAO do caso 16 confere a fila e quem chegou depois.
				if (srv.PorNascerNoPovoamentoDeTeste > 0 && _t < 40) return;
				_porNascer = srv.PorNascerNoPovoamentoDeTeste;
				_sairam = srv.PalcoC_SemPovo(cli.LocalId);
				GD.Print("[dtrava] ===== A TECLA DE TRAVAR O ALVO NO MAIS PERTO (dono, 2026-10-17) =====");
				Conferir(Teclas.NomeDaAcao("travar_alvo") == "L", $"a tecla de fabrica e o L (\"{Teclas.NomeDaAcao("travar_alvo")}\")");
				Conferir(InputMap.HasAction(Teclas.NomeNoMotor("travar_alvo")), "...e ela esta no `InputMap` (e de la que o `LocalPlayer` a le)");
				_obrasAntes = srv.ObrasAgoraNaFotoDeCorpos();
				_longe = srv.ForjarParaAFotoDeCorpos(cli.LocalId, new Vec2(5 * T, 0), "Longe", 50_000);
				_meio = srv.ForjarParaAFotoDeCorpos(cli.LocalId, new Vec2(0, 3.5f * T), "Meio", 50_000);
				_perto = srv.ForjarParaAFotoDeCorpos(cli.LocalId, new Vec2(-2 * T, 0), "Perto", 50_000);
				Conferir(_longe != 0 && _meio != 0 && _perto != 0, "tres corpos de pe ao meu lado: a 5, 3,5 e 2 tiles");
				int outros = srv.OutrosPertoNaFotoDeCorpos(cli.LocalId, 6, _longe, _meio, _perto);
				Conferir(outros == 0, $"PRECONDICAO: mais ninguem de pe a menos de 6 tiles (o mais perto tem que ser um dos tres) -- {outros} de fora");
				Passar();
				break;
			case 1:
				// OS TRES DESENHADOS NA MINHA TELA: a trava escolhe pelo que o CLIENTE ve.
				bool tres = mundo.CorpoDeTeste(_longe) != null && mundo.CorpoDeTeste(_meio) != null && mundo.CorpoDeTeste(_perto) != null;
				if ((!tres && _t < 10) || _t < 1) return;
				Conferir(tres, $"em {_t:0.0}s os tres chegaram pela rede e estao desenhados");
				Apertar();
				Passar();
				break;
			case 2:
				if (!Esperou()) return;
				ConferirAlvo(cli, srv, _perto, "o 1o toque na TECLA trava no MAIS PERTO (o de 2 tiles)");
				Apertar();
				Passar();
				break;
			case 3:
				if (!Esperou()) return;
				ConferirAlvo(cli, srv, _meio, "o 2o toque passa pro seguinte (o de 3,5 tiles)");
				Apertar();
				Passar();
				break;
			case 4:
				if (!Esperou()) return;
				ConferirAlvo(cli, srv, _longe, "o 3o toque passa pro mais longe (o de 5 tiles)");
				Apertar();
				Passar();
				break;
			case 5:
				if (!Esperou()) return;
				ConferirAlvo(cli, srv, _perto, "o 4o toque da a volta: o mais perto de novo");
				Conferir(srv.MatarNaFotoDeCorpos(_perto), "o mais perto MORRE pelo funil de producao (o cadaver fica deitado no lugar)");
				Passar();
				break;
			case 6:
				// O CADAVER CHEGA DEITADO na minha tela antes da pergunta.
				if (_t < 2) return;
				Apertar();
				Passar();
				break;
			case 7:
				if (!Esperou()) return;
				ConferirAlvo(cli, srv, _meio, "com o mais perto CAIDO, o toque pula o cadaver e trava no de pe mais perto (o de 3,5 tiles)");
				cli.SendAlvo(0);
				World.TravaDoMaisLongeDeTeste = true;
				Apertar();
				Passar();
				break;
			case 8:
				if (!Esperou()) return;
				World.TravaDoMaisLongeDeTeste = false;
				Conferir(cli.AlvoId == _longe, $"CONTRA-EXEMPLO (defeito injetado: a fila ao contrario): o primeiro toque pega o MAIS LONGE (alvo {cli.AlvoId}, o longe e {_longe})");
				Passar();
				break;

			// ---------------------------------------------------------- (2026-12-11, o pedido 368) O L DUAS VEZES RAPIDO SOLTA O ALVO
			case 9:
				// O alvo agora e o mais longe, travado pela tecla (o contra-exemplo de cima ja desligado). O 1o toque passa pro seguinte (o
				// de 3,5 tiles) e abre a janela; os toques simples de cima vieram a 0,4 s um do outro, mais que a janela: continuaram simples.
				Conferir(LocalPlayer.JanelaDoDuploL > 0.15 && LocalPlayer.JanelaDoDuploL < 0.4, $"PRECONDICAO (368): a janela do L duplo "
					+ $"({LocalPlayer.JanelaDoDuploL:0.00} s) passa de um quadro (o delta de um quadro nao passa de 0,15 s: o toque do quadro "
					+ "seguinte cai nela) e fica abaixo da folga de 0,4 s entre os toques simples de cima (o `Esperou`): eles continuam simples");
				_chatAntes = Chat.TotalDeLinhasDeTeste;
				Apertar();
				Passar();
				break;
			case 10:
				// O 2o TOQUE NO QUADRO SEGUINTE: a tecla foi solta no comeco deste quadro e e apertada de novo antes do corpo ler (ele le
				// depois do robo, ver o `_Ready`) -- a distancia entre os dois toques e o delta de UM quadro.
				_entreOsToques = _t;
				Apertar();
				Passar();
				break;
			case 11:
				if (!Esperou()) return;
				ConferirAlvo(cli, srv, 0, $"(368) **L DUAS VEZES RAPIDO SOLTA O ALVO**: dois toques a {_entreOsToques:0.000} s um do outro, na "
					+ $"janela de {LocalPlayer.JanelaDoDuploL:0.00} s");
				// O ANEL E O CHAT, pelo que o `MarcarNaCena` deixa: nenhum anel aos pes dos corpos, e o "alvo solto." entre as linhas que o
				// chat ganhou desde o 1o toque (o chat guarda a linha ja na lingua da tela: a conta passa pelo mesmo `Idioma.T`)
				List<string> novas = [.. Chat.LinhasDeTeste().TakeLast((int)(Chat.TotalDeLinhasDeTeste - _chatAntes)).Select(l => l.Texto)];
				int aneis = Aneis(mundo);
				string doChat = string.Join(" | ", novas);
				Conferir(aneis == 0 && novas.Contains(Idioma.T("alvo solto.")),
					$"(368) ...e o anel sai do chao e o chat diz \"alvo solto.\" ({aneis} anel(is) aos pes dos corpos; o chat: \"{doChat}\")");
				// O 3o TOQUE RAPIDO E UM TOQUE NOVO: sem alvo, tres toques em quadros seguidos travam, soltam e travam de novo.
				cli.SendAlvo(0);
				Apertar();
				Passar();
				break;
			case 12:
			case 13:
				Apertar();
				Passar();
				break;
			case 14:
				if (!Esperou()) return;
				ConferirAlvo(cli, srv, _meio, "(368) o 3o toque rapido e um toque novo: trava de novo no de pe mais perto (o de 3,5 tiles), e "
					+ "nao solta outra vez");
				// CONTRA-EXEMPLO: o 2o toque rapido que nao solta (o jogo de antes do pedido), de novo sem alvo.
				cli.SendAlvo(0);
				LocalPlayer.DuploLNaoSoltaDeTeste = true;
				Apertar();
				Passar();
				break;
			case 15:
				Apertar();
				Passar();
				break;
			case 16:
				if (!Esperou()) return;
				LocalPlayer.DuploLNaoSoltaDeTeste = false;
				ConferirAlvo(cli, srv, _longe, "CONTRA-EXEMPLO (368, defeito injetado: o 2o toque rapido nao solta): o L duplo trava no mais "
					+ "perto e passa pro seguinte (o de 5 tiles), e o alvo fica");
				// A CENA SEM QUEM PASSA (ver o caso 0): a fila do povoamento tinha acabado na limpeza, e em quadro nenhum, dos tres corpos
				// ate aqui, alguem de fora chegou a menos de 6 tiles -- as reguas da trava de cima mediram os tres corpos, e mais ninguem.
				Conferir(_porNascer == 0 && _fora == 0, $"PRECONDICAO (368, o povo): o povo saiu da zona antes dos tres corpos ({_sairam} "
					+ $"sairam, {_porNascer} na fila do povoamento) e ninguem de fora chegou a menos de 6 tiles em quadro nenhum da cena "
					+ $"({_fora} no pior quadro)");
				Fechar(srv);
				break;
		}
	}

	private void Fechar(Jandirus.Server.GameServer? srv)
	{
		_acabou = true;
		World.TravaDoMaisLongeDeTeste = false;
		LocalPlayer.DuploLNaoSoltaDeTeste = false;   // (2026-12-11, o pedido 368)
		if (srv != null && _obrasAntes >= 0) srv.LimparAFotoDeCorpos(_obrasAntes);
		foreach (string l in _linhas) GD.Print("[dtrava] " + l);
		GD.Print(_falhas.Count == 0 ? "[dtrava] ===== TUDO OK =====" : $"[dtrava] ===== {_falhas.Count} FALHA(S) =====");
		foreach (string f in _falhas) GD.Print("[dtrava]   - " + f);
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}
}
