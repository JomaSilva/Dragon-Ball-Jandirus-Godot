using System.Text.Json;
using Godot;
using Jandirus.Core.Ai;
using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--chefesteste` -- O LOTE DOS CHEFES E DOS DOIS NERFS (dono, 2026-10-18): *"acido do saibaman ta meio op, da uma nerfada, spirit
/// gun tb ta absurdo, e o freeza n ta usando death beam, outra coisa se o freeza boss spawnar mas fechar o server ele volta? se n ele deveria
/// voltar na forma q ele estava (isso pra todos os chefes n so o freeza), e caso eu feche o server agora sem esse update, faça o server
/// checar se o freeza ou outro boss teve sua saga concluida pra caso n tenha sido concluida mas tenha sido iniciada ou tenham cumprido o
/// requisito dela ela inicie novamente de onde parou ou do começo caso o jogo atualmente n salve muitas informaçoes da saga"*.
///
/// Um cliente cru entra pela porta (o marco da saga e de JOGADOR), e cada familia mede pela porta de PRODUCAO, com o contra-exemplo:
///   A. O CUSPE ACIDO -- a bola sai com um oitavo do dano-base do DM (5; o nerf de 18/10 dava 20, e o dono o baixou de novo em 2026-10-22) e a
///      recarga dobra (2 s). Contra: `CuspeComoNoDmDeTeste`.
///   S. O SPIRIT GUN -- a bola carrega o BP de quem atira, e o multiplicador fica so no dano-base. Contra: `SpiritGunComoNoDmDeTeste`.
///   D. O DEATH BEAM DO FREEZA -- o Freeza de saga, numa luta pelo tique de producao, solta o raio dele.
///   F. A FORMA NO DISCO -- o Freeza de Namek que se transforma por dano vai pro `sagas.json` NA HORA, e volta do reinicio na forma em que
///      estava; o "Save All" grava as sagas, e o fechamento tambem. Contra: `DegrauSoNoProximoEventoDeTeste`.
///   C. O CELL QUE VOLTA DO ALEM -- o tempo que faltava atravessa o reinicio (o relogio do mundo recomeca do zero). Contra:
///      `RessurgeNoRelogioVelhoDeTeste`.
///   I. O VILAO DO INFERNO -- volta do reinicio igual (molde, forma, BP, premio), com o tempo que lhe faltava. Contra: `VilaoSoNaMemoriaDeTeste`.
///   M. O MARCO BATIDO -- quem bateu o marco com a cadeia esperando fica registrado, e a saga dispara na vez dela com ele fora do jogo; a
///      auditoria do boot acha no DISCO quem ja tinha batido, e desfaz o "disparada sem comecar". Contra: `MarcoSoDeQuemEstaAquiDeTeste`,
///      `SemAuditoriaDeTeste`.
///   H. A HORA DO CHEFE (2026-10-18) -- o Freeza de Namek nocauteado na forma 3 nao morre: o golpe letal vira a forma 4, com o anuncio, e a vida
///      inteira; na forma final ele morre; o Cell morre em qualquer forma. Contra: `ChefeMorreAntesDaHoraDeTeste`.
///   R. RESETAR UMA SAGA (2026-10-18) -- o verb de admin lista as sagas pelas escolhas e reseta a do Freeza de Namek (o Freeza morto na forma
///      3): os chefes saem do mundo e, com o heroi no jogo acima do marco, ela recomeca do marco, com a contagem. (2026-12-09, o pedido 352) O
///      RESET CONFERE O MARCO: o registro de quem o bateu -- o desta saga e o das seguintes -- so fica se ele continua acima dele (no jogo pelo
///      corpo, em qualquer lugar; fora pela copia gravada); sem registro, quem esta no jogo e, fora dele, o disco (menos nos elos de planeta,
///      pela raca, sem a conta banida e sem a copia de quem esta no jogo). Sem ninguem ela volta a dormir e ninguem chega; o admin le quem a
///      traz de volta. Contra: `ResetSoRecomecaDeTeste`, `ResetSemODiscoDeTeste`, `DiscoContaQuemEstaNoJogoDeTeste`.
///   P. PULAR OS DIAS (2026-10-18) -- o verb de admin poe no mundo, na hora, o chefe que estava a caminho. Contra: `AgoraEsperaAViradaDeTeste`.
///   V. PULAR UMA SAGA JA COM O CHEFE MORTO (2026-10-20) -- o verb de admin fecha a saga vencida: o Freeza no mundo (com a Death Ball no ar)
///      sai, o Cell que ia voltar Super Perfeito nao volta, a saga adormecida do Boo fecha com ele derrotado; os derrotados viram vilao do
///      Inferno. Contra: `PularSoAFaseDeTeste`.
///   N. NAMEK SALVA (2026-10-19) -- o Freeza caido quando o prazo vence nao ergue a Death Ball; morto nessa janela, a saga fecha vencida e o
///      planeta fica. As familias estao em `GameServer.NamekSalvaTeste.cs`. Contra: `EsferaSobeNoChaoDeTeste`.
///   T. A TROPA DO FREEZA EM NAMEK (2026-10-18) -- o desembarque, a esfera do chao, o povo, quem carrega, o derrotado e a partida com o
///      chefe. As familias estao em `GameServer.TropaTeste.cs`, com os contra-exemplos de cada uma.
///   Q. O CHEFE COM FORMA POR VIR NAO SE ABSORVE (2026-11-13, o pedido 232k) -- o Freeza de Namek e o Cell da cadeia, nocauteados antes da
///      ultima forma, ouvem o Majin e o bio-androide recusar e continuam no mundo; a ultima forma, o corpo de saga fora da cadeia e o chefe
///      de um degrau so continuam se absorvendo. Contra: os binarios do ciclo (`ag/babidi`).
///
/// O MUNDO VOLTA COMO ESTAVA: o estado das sagas e fotografado e devolvido (e regravado) no fim, os chefes e corpos saem, e a conta
/// plantada no disco e apagada.
/// </summary>
public sealed partial class GameServer
{
	private const string ContaDaBancadaDosChefes = "bancada_chefes_ag";
	private const string ContaPlantadaDosChefes = "bancada_chefes_disco";
	private const string ContaDoEcoDosChefes = "bancada_chefes_eco";   // (2026-12-08, o pedido 325) quem renasce com o eco da reencarnacao

	private bool _chefesRodando, _chefesJaRodou;
	private int _chOk, _chFalhou;

	private void AfirmarCh(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _chOk++; GD.Print($"[chefes]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _chFalhou++; GD.PrintErr($"[chefes]   FALHA {nome}   [{detalhe}]"); }
	}

	public void RodarBancadaDosChefes(int porta)
	{
		if (_chefesRodando || _chefesJaRodou) return;
		_chefesRodando = _chefesJaRodou = true;
		_chOk = _chFalhou = 0;
		_pjProximoCorredor = 8;
		_pjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDeProjetil);
		GD.Print("[chefes] ================ OS CHEFES E OS DOIS NERFS (dono, 2026-10-18) ================");

		EstadoDasSagas guardado = _sagas;
		double relogioGuardado = _relogioDoMundo;
		var cli = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, cli);
		ServerPlayer? pl = null;
		double bpGuardado = 0;
		double? nascimentoGuardado = null;   // (2026-12-08, o pedido 325) o nascimento do heroi, devolvido no fim
		try
		{
			pl = mesa.EntraNoMundo(cli, ContaDaBancadaDosChefes, "Testemunha");
			AfirmarCh("(montagem) o cliente entra pela porta e e jogador; a Terra tem mapa; a cadeia de sagas e o catalogo de moldes carregaram",
					  pl != null && EhJogador(pl) && _pjMapa != null && _cadeia.Length == 6 && _moldes != null);
			// (2026-11-01, o pedido 210) seis elos: os quatro do DM e os dois da saga Saiyajin, entre o Freeza no Vegeta e Namek
			if (pl == null || _pjMapa == null || _moldes == null || _cadeia.Length != 6) return;
			bpGuardado = pl.Ficha.BP;
			// (2026-12-08, o pedido 325) O HEROI CONTA O BP INTEIRO COMO GANHO (o nascimento 0), como antes do pedido: esta bancada poe o BP
			// no marco exato. O marco pelo BP ganho (o nascimento descontado) e medido na M3 da `--chefesteste`. Devolvido no fim.
			nascimentoGuardado = pl.Ficha.bpDeNascimento;
			pl.Ficha.bpDeNascimento = 0;

			OCuspeAcido();
			OSpiritGun();
			ODeathBeamDoFreeza();
			AFormaNoDisco();
			OCellQueVoltaDoAlem();
			OVilaoDoInfernoVolta();
			OMarcoBatido(pl);
			OMarcoDoCellEm20M(pl);   // (2026-10-26) o dono: a saga do Cell aos 20M, e nao aos 5M
			OMarcoPeloBpGanho(pl, porta);   // (2026-12-08, o pedido 325) o marco pelo BP ganho, e nao pelo de nascimento
			AHoraDoChefe();
			OChefeDeSagaMata();
			NamekSalvaDoFreezaCaido();   // (2026-10-19) ver `GameServer.NamekSalvaTeste.cs`
			ResetarUmaSaga(pl);
			PularOsDiasDaSaga(pl);
			PularUmaSaga(pl);
			ATropaDoFreeza(pl);
			AAfterimageDosViloes();   // (2026-10-30, o pedido 187)
			OChefeComFormaPorVirNaoSeAbsorve();   // (2026-11-13, o pedido 232k)
			ConferirVampa(pl);   // (2026-12-15, o pedido 394) o planeta, o primeiro pouso e as fases do chefe
		}
		catch (Exception e)
		{
			AfirmarCh("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			CuspeComoNoDmDeTeste = false;
			SpiritGunComoNoDmDeTeste = false;
			DegrauSoNoProximoEventoDeTeste = false;
			RessurgeNoRelogioVelhoDeTeste = false;
			VilaoSoNaMemoriaDeTeste = false;
			MarcoSoDeQuemEstaAquiDeTeste = false;
			SemAuditoriaDeTeste = false;
			RegistroVelhoValeDeTeste = false;
			ChefeMorreAntesDaHoraDeTeste = false;
			PularSoAFaseDeTeste = false;
			AgoraEsperaAViradaDeTeste = TropaNaoVemDeTeste = TropaFicaSemOChefeDeTeste = SoldadoComoHostilComumDeTeste = false;
			SoldadoDerrotadoVoltaDeTeste = SoldadoIgnoraQuemCarregaDeTeste = SoldadoNaoSeguraEsferaDeTeste = false;
			SoldadoProvocaOPovoDeTeste = EsferaSomeComOSoldadoDeTeste = false;
			EscutaDoRoteiro = null;
			EscutaDeEscolhas = null;
			DiscoComAsBancadasDeTeste = false;
			ResetSoRecomecaDeTeste = ResetSemODiscoDeTeste = DiscoContaQuemEstaNoJogoDeTeste = false;   // (2026-12-09, o pedido 352) a familia R
			Fighter.ChefeSemPisoDeTanqueDeTeste = false;
			AtivasRaciaisNaIa.IaSemAtivasDeTeste = false;   // (2026-10-22) a familia L a liga -- ver `OChefeDeSagaMata`

			foreach (ServerPlayer c in ChefesNoMundo()) RemoverNpc(c);
			TirarATropaDaBancada();
			if (_vilaoDoInferno is { } v && _players.TryGetValue(v.Npc, out ServerPlayer? corpoDoVilao)) RemoverNpc(corpoDoVilao);
			_vilaoDoInferno = null;
			_vilaoPorRetomar = null;
			if (pl != null) pl.Ficha.BP = bpGuardado;
			if (pl != null && nascimentoGuardado is { } nascimentoDoHeroi) pl.Ficha.bpDeNascimento = nascimentoDoHeroi;
			_relogioDoMundo = relogioGuardado;
			_sagas = guardado;
			_sagasPorRetomar = false;
			SalvarSagas();

			LimparTudoDaBancada();
			mesa.Fecha();
			if (_store != null)
				foreach (string conta in new[] { ContaDaBancadaDosChefes, ContaPlantadaDosChefes, ContaDoEcoDosChefes })
					try
					{
						string caminho = System.IO.Path.Combine(_store.Pasta, conta + ".json");
						if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
					}
					catch (Exception e) { GD.PushWarning($"[chefes] nao apaguei '{conta}': {e.Message}"); }
			_chefesRodando = false;
			GD.Print($"[chefes] ================ {_chOk} OK, {_chFalhou} FALHA(S) ================");
		}
	}

	// (2026-12-15, o pedido 394) O cliente real da bancada faz a viagem. O livro e guardado e devolvido so na memoria.
	private void ConferirVampa(ServerPlayer pl)
	{
		SistemaSolar s = Sistemas.ComPreFeito.Single(x => x.PreFeito.Nome == "Vegeta");
		PlanetaNoEspaco p = Sistemas.Vampa;
		ZoneKey z = Espaco.ZonaDe(p);
		int k = s.Orbitas;
		Vec2 centro = s.Estrela.Pos;
		AfirmarCh("V1. (pedido 394) Vampa e um mundo a mais, oposto ao da orbita 2 e fora da carta",
			p.Nome == "Vampa" && !p.Premade && !s.NaCarta(k) && s.Planetas().Count(x => x.Nome == p.Nome) == 1
			&& Enumerable.Range(0, k).All(i => s.NaCarta(i) && s.Planeta(i).Seed != p.Seed)
			&& ((p.Pos - centro) + (s.Planeta(2).Pos - centro)).Length < 1
			&& !Civilizacao.Tem(p) && !Jandirus.Core.Npc.BillsEWhis.Casas(SeedDoUniverso).Any(c => c.Corpo.Seed == p.Seed));
		AfirmarCh("V2. (pedido 394) o disco no espaco e pousavel sem o Nav",
			Espaco.PlanetaSob(SeedDoUniverso, p.Pos) is { Nome: "Vampa" } sob && sob.Seed == z.Seed
			&& Espaco.PorPerto(SeedDoUniverso, p.Chunk).Count(x => x.Seed == z.Seed) == 1);
		AfirmarCh("V3. (pedido 394) o endereco sobrevive a um login frio e recusa outra seed",
			CorpoGerado.DaZona(SeedDoUniverso, z) is { } volta && volta.K == k && volta.Corpo.Pos.Equals(p.Pos)
			&& CorpoGerado.DaZona(SeedDoUniverso, ZoneKey.Procedural("Vampa", z.Seed + 1)) == null);
		AfirmarCh("V3b. (pedido 394) o dominio aponta para o corpo certo",
			EnderecoDoCorpo(SeedDoUniverso, p) == (s.Id.Sx, s.Id.Sy, k)
			&& CorpoDoDominio(new Dominio { Planeta = z.Name, Seed = z.Seed, Sx = s.Id.Sx, Sy = s.Id.Sy, K = k }) is { Nome: "Vampa" });

		ZoneKey origem = pl.Zone;
		Vec2 pos = pl.Pos;
		var antes = _batismos.Todos.ToList();
		bool soMemoria = BatismosSoNaMemoriaDeTeste;
		var escuta = EscutaDeAnuncios;
		var poderes = pl.Poderes;
		const string sense = Jandirus.Core.Skills.SenseEmNiveis.Path;
		int nivel = pl.Niveis.Nivel(sense);
		int Quantos() => _players.Values.Count(EhOBrolyDeVampa);
		bool Sente()
		{
			pl.Poderes = (pl.Poderes | Protocol.Poder.Sense) & ~Protocol.Poder.Scouter;
			pl.Niveis.Por(sense, AlcanceUniverso);
			return SentidosDe(pl).Lista.Any(o => o.Chefe && o.Zona == z.Name);
		}
		try
		{
			BatismosSoNaMemoriaDeTeste = true;
			_batismos.Limpar();
			MoveToZone(pl.Id, ZonaDoEspaco, p.Pos);
			MundoDaZona(z, p);
			if (_gerando.TryGetValue(z.Hash, out GeracaoEmVoo? voo)) voo.Tarefa.Wait();
			TickDasGeracoes();
			_batismos.Abrir(ChaveDeVampa, z.Name);   // um registro sem descobridor nao e uma chegada
			TickDoRoteiro();
			AfirmarCh("V4. (pedido 394) o planeta pronto sem pouso nao revela Broly nem ao Sense do universo",
				MundoDaZona(z) != null && !Sente() && Quantos() == 0);

			bool pousou = PousarEmProcedural(pl, p);
			TickDoRoteiro();
			AoPisarNoMundo(pl);
			TickDoRoteiro();
			ServerPlayer? broly = _players.Values.FirstOrDefault(EhOBrolyDeVampa);
			AfirmarCh("V5. (pedido 394) o primeiro pouso de jogador acorda exatamente um chefe",
				pousou && pl.Zone.Equals(z) && _batismos.De(ChaveDeVampa)?.AssinaturaDoDescobridor == pl.Assinatura
				&& Quantos() == 1 && broly != null && broly.Zone.Equals(z));
			if (broly?.Papel == null) return;

			AfirmarCh("V6. (pedido 394) decolar devolve a mesma orbita e agora o Sense encontra o chefe",
				DecolarDeProcedural(pl) && pl.Zone.Equals(ZonaDoEspaco) && (pl.Pos - Espaco.PontoDeDecolagem(p)).Length < 1 && Sente(),
				$"{pl.Zone}, nivel {NivelDoSense(pl)}, chefes {Quantos()}");
			AfirmarCh("V7. (pedido 394) Broly e um Saiyajin Lendario normal na base, com 100 bilhoes e voo",
				broly.Name == "Broly" && broly.Race == "Saiyan" && broly.Ficha.Class == "Legendary" && broly.Ficha.SaiyanLineage == "Saiyan"
				&& broly.Ficha.BP == 100_000_000_000d && broly.Forma.NaBase && broly.Papel.Estagio == 0 && broly.Papel.Molde.Estagios.Length == 4
				&& broly.Perfil.Voa && broly.Visual.Cabelo == "Broly" && broly.Visual.Roupa.Count >= 3,
				$"{broly.Name} {broly.Race} {broly.Ficha.Class} {broly.Ficha.SaiyanLineage}, {broly.Ficha.BP}, roupa {broly.Visual.Roupa.Count}");

			EscutaDeAnuncios = [];
			bool sobe = true, cena = true, multiplicador = true, furia = true, absorcao = ChefeQueNaoSeAbsorve(broly);
			string[] formas = ["wrathful", "c_type", "legendary"];
			for (int i = 0; i < formas.Length; i++)
			{
				if (i == 1)
				{
					broly.Combate.Nocautear(30);
					sobe &= !broly.Combate.Morrer();
				}
				else
				{
					BodyPart membro = broly.Combate.Corpo.Partes.First();
					membro.Vida = membro.VidaMax * 0.2;
					broly.Combate.SincronizarVida();
					TickDoRoteiro();
				}
				string id = formas[i];
				sobe &= broly.Papel.Estagio == i + 1 && broly.Forma.Atual == id && !broly.Ficha.KO && !broly.Ficha.dead;
				cena &= EmCena(broly) && ChefeParadoNaCena(broly) && broly.Combate.Intocavel
					&& EscutaDeAnuncios.Any(a => a.Quem == broly.Id && a.Para == id && a.Degrau == Jandirus.Core.Forms.DegrauDeCena.Estreia);
				TickDaFuriaLendaria(broly, 0.1);
				furia &= broly.CerebroDaPosse == null;
				broly.Combate.EntrarEmCombate();
				TickDaForma(broly, broly.CenaSegundos + 0.1);
				double fator = Jandirus.Core.Forms.Catalogo.Multiplicador(id, new Jandirus.Core.Forms.Maestrias(), Perfil(broly), broly.Forma.CombateSegundos);
				multiplicador &= broly.Ficha.BP == 100_000_000_000d && Math.Abs(broly.Ficha.ssjBuff - fator) < 1e-6 && broly.Forma.Maestria.De(id) == 0;
				TickDaFuriaLendaria(broly, 0.1);
				furia &= broly.FuriaAte > 0;
				broly.FuriaAte = -1;
				TickDaFuriaLendaria(broly, 0.1);
				furia &= broly.CerebroDaPosse != null;
			}
			AfirmarCh("V8. (pedido 394) os ferimentos e o golpe fatal avancam uma fase de cada vez", sobe);
			AfirmarCh("V9. (pedido 394) as tres estreias congelam o chefe e o deixam intocavel", cena);
			AfirmarCh("V10. (pedido 394) sem pular fases por absorcao", absorcao && !ChefeQueNaoSeAbsorve(broly));
			AfirmarCh("V11. (pedido 394) BP base fixo, multiplicador e rampa do LSSJ sem maestria", multiplicador);
			AfirmarCh("V12. (pedido 394) a furia toma o corpo nas tres formas depois da cena", furia);

			var opcoes = new JsonSerializerOptions { IncludeFields = true };
			var salvo = JsonSerializer.Serialize(_batismos.Todos.ToList(), opcoes);
			RemoverNpc(broly);
			_batismos.Substituir(JsonSerializer.Deserialize<List<NomeDePlaneta>>(salvo, opcoes)!);
			TickDoRoteiro();
			ServerPlayer? voltaDoChefe = _players.Values.FirstOrDefault(EhOBrolyDeVampa);
			AfirmarCh("V13. (pedido 394) o chefe retoma o Full Power do save, sem repetir a estreia",
				voltaDoChefe is { Papel.Estagio: 3 } && voltaDoChefe.Forma.Atual == "legendary" && !EmCena(voltaDoChefe) && Quantos() == 1);
			if (voltaDoChefe?.Papel == null) return;
			// A seguir, cada prova parte da ultima forma, inclusive na rodada com o defeito de retomada.
			ServerPlayer b = voltaDoChefe;
			b.Papel.Estagio = 3;
			void PrepararFinal()
			{
				b.Combate.Curar();
				EntrarNoDegrau(b, 0, anunciar: false);
			}
			PrepararFinal();
			Transformar(b, subir: false);
			AfirmarCh("V14. (pedido 394) a IA nao pode reverter a fase", b.Forma.Atual == "legendary");
			PrepararFinal();
			b.Ficha.Ki = 0;
			TickDaForma(b, 1);
			AfirmarCh("V15. (pedido 394) mesmo com o Ki esgotado o chefe nao perde a fase", b.Forma.Atual == "legendary" && b.Ficha.Ki == 0);
			PrepararFinal();
			b.Combate.Nocautear(30);
			TickDaForma(b, 1);
			AfirmarCh("V16. (pedido 394) a fase atravessa o nocaute", b.Ficha.KO && b.Forma.Atual == "legendary");
			PrepararFinal();
			bool perdeu = b.Combate.Morrer();
			_npcsPraTirar.Remove(b);
			RemoverNpc(b);
			TickDoRoteiro();
			AfirmarCh("V17. (pedido 394) o golpe fatal da ultima fase encerra o encontro", perdeu && Quantos() == 0 && _batismos.De(ChaveDeVampa)?.EstagioDeBroly == -1);
		}
		finally
		{
			foreach (ServerPlayer npc in _players.Values.Where(EhOBrolyDeVampa).ToList())
			{
				_npcsPraTirar.Remove(npc);
				RemoverNpc(npc);
			}
			EscutaDeAnuncios = escuta;
			pl.Niveis.Por(sense, nivel);
			pl.Poderes = poderes;
			_batismos.Substituir(antes);
			BatismosSoNaMemoriaDeTeste = soMemoria;
			MoveToZone(pl.Id, origem, pos);
			if (_zonasGeradas.ContainsKey(z.Hash) && ZoneList(z.Hash).Count == 0) DescarregarOMundoGerado(z.Hash);
		}
	}

	// =====================================================================
	// A) O CUSPE ACIDO
	// =====================================================================
	private void OCuspeAcido()
	{
		GD.Print("[chefes] -- A) o cuspe acido: um oitavo do dano-base do DM (o segundo nerf, 2026-10-22) e o dobro da recarga --");
		ServerPlayer saiba = ForjarV2("Saibaman da bancada", TerraFirmeG12(12), 50_000, "Saibaman");
		saiba.Livro.Dar("/datum/skill/saiba/Acid_Spit");
		saiba.Facing = Facing.East;

		// um cuspe pela porta de producao: o dano-base da bola que saiu, a recarga que ficou armada, e se o segundo aperto (meio tempo depois)
		// foi recusado e o de depois do prazo saiu
		(double Dano, long Recarga, bool MeioTempoRecusa, bool DepoisSai) Cuspir()
		{
			_cuspeProntoG14.Remove(saiba.Id);
			saiba.Ficha.Ki = saiba.Ficha.MaxKi;
			long agora = NowMs();
			UsarHabilidade(saiba, "Acid_Spit");
			Projetil? bola = ProjeteisDaZona(saiba.Zone.Hash).LastOrDefault(p => p.Dono == saiba.Id && p.Nome == "Cuspe Acido");
			long recarga = _cuspeProntoG14.GetValueOrDefault(saiba.Id) - agora;
			int antes = ProjeteisDaZona(saiba.Zone.Hash).Count(p => p.Dono == saiba.Id);
			// "meio tempo depois": o prazo armado puxado pra perto, pela metade -- a bancada nao espera relogio de parede
			_cuspeProntoG14[saiba.Id] = NowMs() + recarga / 2;
			saiba.Ficha.Ki = saiba.Ficha.MaxKi;
			UsarHabilidade(saiba, "Acid_Spit");
			bool recusou = ProjeteisDaZona(saiba.Zone.Hash).Count(p => p.Dono == saiba.Id) == antes;
			_cuspeProntoG14[saiba.Id] = NowMs() - 1;
			saiba.Ficha.Ki = saiba.Ficha.MaxKi;
			UsarHabilidade(saiba, "Acid_Spit");
			bool saiu = ProjeteisDaZona(saiba.Zone.Hash).Count(p => p.Dono == saiba.Id) > antes;
			foreach (Projetil p in ProjeteisDaZona(saiba.Zone.Hash).Where(p => p.Dono == saiba.Id).ToList()) p.Vivo = false;
			return (bola?.BaseDano ?? -1, recarga, recusou, saiu);
		}

		var agora2 = Cuspir();
		// (2026-10-22) O SEGUNDO NERF: *"tao falando q ele ta MUITO op dando one shot em npcs em torneios"* -- o dano-base 5, a escolha do dono
		double daBolaBasica = saiba.Ficha.Ekioff * Jandirus.Core.Combat.DanoDeKi.Log10Min(saiba.Ficha.blastskill, 10);
		AfirmarCh("**O CUSPE ACIDO NERFADO** (*\"acido do saibaman ta meio op, da uma nerfada\"* e, em 2026-10-22, *\"tao falando q ele ta MUITO op "
				  + "dando one shot em npcs em torneios\"*): pela porta de producao, a bola sai com dano-base 5 (o DM: 40, o do Kikoho; o nerf de "
				  + "18/10: 20) e a recarga e de 2 s (o DM: 1) -- um dezesseis avos do dano por segundo do DM; meio prazo depois o segundo cuspe e "
				  + "recusado, e depois do prazo ele sai",
				  Math.Abs(agora2.Dano - 5) < 1e-9 && agora2.Recarga is >= 1990 and <= 2010 && agora2.MeioTempoRecusa && agora2.DepoisSai,
				  $"dano-base {agora2.Dano} (a bola basica deste corpo: {daBolaBasica:0.##}); recarga {agora2.Recarga} ms; meio prazo recusa "
				  + $"{agora2.MeioTempoRecusa}; depois sai {agora2.DepoisSai}");

		CuspeComoNoDmDeTeste = true;
		(double Dano, long Recarga, bool MeioTempoRecusa, bool DepoisSai) doDm;
		try { doDm = Cuspir(); }
		finally { CuspeComoNoDmDeTeste = false; }
		AfirmarCh("(defeito injetado: o cuspe do DM) a bola volta a sair com 40 e a recarga com 1 s -- a regua de cima REPROVA",
				  Math.Abs(doDm.Dano - 40) < 1e-9 && doDm.Recarga is >= 990 and <= 1010, $"dano-base {doDm.Dano}; recarga {doDm.Recarga} ms");
		RemoverNpc(saiba);
	}

	// =====================================================================
	// S) O SPIRIT GUN
	// =====================================================================
	private void OSpiritGun()
	{
		GD.Print("[chefes] -- S) o Spirit Gun: a bola carrega o BP de quem atira; o multiplicador so no dano-base --");
		Vec2 chao = TerraFirmeG12(12);
		ServerPlayer atirador = ForjarV2("Yusuke da bancada", chao, 50_000);
		ServerPlayer alvo = ForjarV2("Alvo do Spirit Gun", chao + new Vec2(6 * ZoneCollision.TileSize, 0), 50_000);
		atirador.Livro.Dar(PathDoSpiritGun);
		atirador.Facing = Facing.East;
		// O MAXIMO QUE O JOGO DA: o nivel 2 do Spirit Gun (x2 e x1,25) e o nivel 1 do Spirit Fist (x2, `Spirit.dm:419`) -- x5.
		atirador.Ficha.SpiritBallDamage = 5;

		(double RazaoDoBp, double Base, double Dano) Atirar()
		{
			_prontoG3.Remove(atirador.Id);
			atirador.Ficha.maxstamina = atirador.Ficha.stamina = 1e7;
			UsarHabilidade(atirador, "Spirit_Gun");
			Projetil? bola = ProjeteisDaZona(atirador.Zone.Hash).LastOrDefault(p => p.Dono == atirador.Id && p.Nome == "Spirit Gun");
			if (bola == null) return (-1, -1, -1);
			double r = bola.Bp / Math.Max(atirador.Ficha.expressedBP, 1e-9);
			double dano = DanoFinalDe(bola, alvo);
			bola.Vivo = false;
			return (r, bola.BaseDano, dano);
		}

		var agora = Atirar();
		SpiritGunComoNoDmDeTeste = true;
		(double RazaoDoBp, double Base, double Dano) doDm;
		try { doDm = Atirar(); }
		finally { SpiritGunComoNoDmDeTeste = false; }

		AfirmarCh("**O SPIRIT GUN NERFADO** (*\"spirit gun tb ta absurdo\"*): com o multiplicador no maximo do jogo (x5), a bola carrega o BP de "
				  + "QUEM ATIRA (x1, e nao x5) e o dano-base x5 -- o dano contra um igual cai a um quinto: linear no nivel, e nao ao quadrado",
				  Math.Abs(agora.RazaoDoBp - 1) < 1e-6 && Math.Abs(agora.Base - 5) < 1e-9 && doDm.Dano > 0 && Math.Abs(agora.Dano / doDm.Dano - 0.2) < 0.02,
				  $"BP da bola x{agora.RazaoDoBp:0.##}; dano-base {agora.Base}; dano contra um igual {agora.Dano:0.##} (o do DM {doDm.Dano:0.##})");
		AfirmarCh("(defeito injetado: o Spirit Gun do DM) a bola volta a carregar x5 o BP de quem atira -- a regua de cima REPROVA",
				  Math.Abs(doDm.RazaoDoBp - 5) < 1e-6, $"BP da bola x{doDm.RazaoDoBp:0.##}");
		RemoverNpc(atirador);
		RemoverNpc(alvo);
	}

	// =====================================================================
	// D) O DEATH BEAM DO FREEZA
	// =====================================================================
	/// <summary>
	/// UMA LUTA DE VERDADE: o Freeza de Namek nasce pela porta dos NPCs (`NascerNpc`) e e armado como o nascimento de saga o arma (o BP pinado,
	/// o degrau, a caca do planeta, o Ki de chefe); o alvo e um saco do mesmo poder, de pe, imposto como presa (`PresaDoRoteiro`, a porta do
	/// torneio e do Cell). O tique e o de producao, na ordem do `_Process` (as grades, o combate, os relogios do corpo -- o VOO mora la --, os
	/// corpos, os canais, os projeteis, os embates, os dois prazos da IA e o roteiro a 1 Hz). O que se mede e o que SAI da mao dele.
	///
	/// A PRIMEIRA RODADA DESTA FAMILIA (job92) ACHOU A CAUSA: o tanque de NPC do Freeza era 259 de Ki, e o Death Beam cobra 975 por ciclo
	/// (`kireq*25`, `DeathBeam.dm:46`) -- a IA nunca o achava pagavel. Daí o piso do tanque do chefe (`Fighter.PisoDoTanqueDeChefe`).
	/// </summary>
	private void ODeathBeamDoFreeza()
	{
		GD.Print("[chefes] -- D) o Death Beam do Freeza: numa luta, ele solta o raio dele --");
		(int DeathBeams, string Tiros) agora = LutaDoFreeza(90);
		AfirmarCh("**O FREEZA SOLTA O DEATH BEAM** (*\"o freeza n ta usando death beam\"*): numa luta de 90 s pelo tique de producao, o raio dele "
					  + "sai da mao dele, no rodizio do arsenal -- e o tanque de chefe (com o piso) paga o aluguel de 975+ por ciclo",
					  agora.DeathBeams >= 1, $"{agora.DeathBeams} Death Beam(s); tiros {agora.Tiros}");

		Fighter.ChefeSemPisoDeTanqueDeTeste = true;
		(int DeathBeams, string Tiros) comODefeito;
		try { comODefeito = LutaDoFreeza(40); }
		finally { Fighter.ChefeSemPisoDeTanqueDeTeste = false; }
		AfirmarCh("(defeito injetado: o tanque de NPC, o jogo de antes) o Freeza luta sem soltar um Death Beam -- so Ki Wave e o que cabe no tanque "
					  + "-- e a regua de cima REPROVA", comODefeito.DeathBeams == 0, $"tiros {comODefeito.Tiros}");
	}

	/// <summary>A LUTA DO FREEZA CONTRA O SACO, por <paramref name="segundos"/> de tique de producao. Devolve quantos Death Beams sairam e o resumo dos tiros.</summary>
	private (int DeathBeams, string Tiros) LutaDoFreeza(int segundos)
	{
		const float T = ZoneCollision.TileSize;
		Vec2 chao = TerraFirmeG12(16);
		MoldeDeNpc molde = _moldes!.Get("freeza_namek")!;
		ServerPlayer? freeza = NascerNpc("freeza_namek", ZonaDaBancadaDeProjetil, chao, 9_700);
		if (freeza?.Papel == null) { AfirmarCh("(montagem) o Freeza de Namek nasce pela porta dos NPCs", false); return (-1, ""); }
		ArmarComoChefeDeSaga(freeza, molde);
		Vec2 doSaco = new(chao.X + 6 * T, chao.Y);
		ServerPlayer saco = Forjar("Saco do Freeza", doSaco, freeza.Ficha.BP);
		freeza.Papel.PresaDoRoteiro = saco.Id;
		if (freeza.Cerebro != null) freeza.Cerebro.Explicando = true;

		Arsenal a = ArsenalDeLonge(freeza);
		GD.Print($"[chefes]      Freeza: BP {freeza.Ficha.BP:N0}, Ki {freeza.Ficha.MaxKi:N0} (BaseDrain {freeza.Ficha.BaseDrain():0.##}); arsenal: "
						+ string.Join("; ", Enumerable.Range(0, a.Quantas).Select(i =>
							$"{a[i].Id} [{a[i].AlcanceMin / T:0.#}-{a[i].AlcanceMax / T:0.#} tiles, {a[i].CustoDeKi:N0} Ki]")));

		var decisoes = new Dictionary<string, int>();
		var canais = new List<string>();
		var tiros = new Dictionary<int, string>();
		int noAr = 0, tiques = segundos * 30;
		for (int i = 0; i < tiques; i++)
		{
			// o saco nao cai, nao foge e nao morre: quem esta sendo medido e o Freeza
			if (saco.Ficha.KO) saco.Combate.Levantar();
			saco.Combate.Corpo.Restaurar();
			saco.Combate.SincronizarVida();
			saco.Pos = doSaco;
			TiqueDaLutaDeChefe(i);

			string porque = freeza.Cerebro?.Porque ?? "";
			int dois = porque.IndexOf(':');
			string chave = dois > 0 ? porque[..dois] : porque;
			if (chave.Length > 0) decisoes[chave] = decisoes.GetValueOrDefault(chave) + 1;
			if (_canais.TryGetValue(freeza.Id, out CanalDeKi? c) && (canais.Count == 0 || canais[^1] != c.Verbo)) canais.Add(c.Verbo);
			else if (!_canais.ContainsKey(freeza.Id) && canais.Count > 0 && canais[^1] != "-") canais.Add("-");
			foreach (Projetil p in ProjeteisDaZona(freeza.Zone.Hash))
				if (p.Dono == freeza.Id && !tiros.ContainsKey(p.Id)) tiros[p.Id] = p.Nome;
			if (freeza.Voando) noAr++;
		}

		string resumo = string.Join(", ", tiros.Values.GroupBy(n => n).Select(g => $"{g.Key} x{g.Count()}"));
		GD.Print($"[chefes]      em {segundos} s: decisoes {string.Join("; ", decisoes.OrderByDescending(d => d.Value).Select(d => $"{d.Key} x{d.Value}"))}");
		GD.Print($"[chefes]      canais abertos: {string.Join(" ", canais.Where(x => x != "-"))}");
		GD.Print($"[chefes]      tiros: {resumo}; no ar {noAr * 100 / tiques}% do tempo");

		RemoverNpc(freeza);
		RemoverNpc(saco);
		LimparEmbatesDaBancada();
		return (tiros.Values.Count(n => n == "Death Beam"), resumo);
	}

	// =====================================================================
	// K) (2026-10-30, o pedido 187) A AFTERIMAGE DOS VILOES DE SAGA E DO BILLS
	// =====================================================================
	/// <summary>
	/// O dono: *"faca todo vilao de saga e o bills terem after image desbloqueado"*. Todo chefe da CADEIA (o `npcs.json`: o Freeza de Vegeta e
	/// o de Namek, os dois androides, o Cell e o Boo), o Cell Jr. (o clone do Cell nos Jogos) e o Bills nascem pela porta de producao
	/// (`NascerNpc`) sabendo a Afterimage Technique, no nivel das skills dele, e a USANDO: e a pergunta da piscada da IA (`UsaAMiragem`). A lista
	/// sai da cadeia, e nao de uma lista escrita aqui: o chefe de uma saga nova cai nesta regua sozinho, e reprova se nascer sem ela. O Whis e a
	/// tropa ficam de fora (o pedido diz "vilao de saga" e "o bills").
	///
	/// PELO MOLDE, E NAO PELO SORTEIO: os sete viloes a recebem nas `dadas`. A vocacao de alguns tambem chega nela, mas SORTEANDO -- medido no
	/// ag/vilaomiragem: sem as `dadas`, os Androides nasceram com ela numa rodada e sem ela nas duas seguintes. Por isso cada um tem duas reguas:
	/// a de nascer com ela (o que o jogo faz) e a do molde (a que nao depende da sorte, e a que um molde que perca a linha reprova sempre). O
	/// Bills e o caso que nao sorteia: o `todasDaVocacao` dele compra a arvore inteira, e e por ele que a regua o cobra.
	/// </summary>
	private void AAfterimageDosViloes()
	{
		GD.Print("[chefes] -- K) (o pedido 187) todo vilao de saga e o Bills nascem com a Afterimage --");
		List<string> viloes = [.. _cadeia.SelectMany(e => e.Chefes).Select(c => c.Molde)
								  .Append(TorneioDoCell.MoldeDoCellJr).Distinct(StringComparer.Ordinal)];
		List<string> moldes = [.. viloes.Append(BillsEWhis.MoldeDoBills)];
		ulong semente = 18_700;
		// (2026-12-15, o pedido 389) O sorteio de cada chefe passa pelas duas portas do voo, mesmo sem os 2 mil de BP.
		var semVoo = new List<string>();
		foreach (string id in moldes)
		{
			ServerPlayer? npc = NascerNpc(id, ZonaDaBancadaDeProjetil, TerraFirmeG12(16), semente++);
			AfirmarCh($"(o pedido 187) **{id} nasce com a Afterimage**: sabe a tecnica e a usa (a pergunta da piscada da IA)",
					  npc != null && npc.Livro?.Sabe(PathDoZanzoken) == true && UsaAMiragem(npc),
					  npc == null ? "nao nasceu" : $"{npc.Livro?.Aprendidas.Count ?? 0} skills, a Afterimage no nivel {npc.Niveis.Nivel(PathDoZanzoken):0}");
			if (_cadeia.Any(elo => elo.Chefes.Any(c => c.Molde == id))
				&& (npc == null || NivelDeVoo(npc) < 1 || !PodeVoar(npc) || !npc.Perfil.Filtrar(LerCapacidades(npc)).PodeVoar))
				semVoo.Add(id);

			if (npc != null) RemoverNpc(npc);
			MoldeDeNpc? m = _moldes!.Get(id);
			if (id == BillsEWhis.MoldeDoBills)
				AfirmarCh("(o pedido 187) **...e o Bills a compra pela vocacao INTEIRA** (`todasDaVocacao`): sem sorteio", m?.TodasDaVocacao == true,
						  $"todasDaVocacao={m?.TodasDaVocacao}");
			else
				AfirmarCh($"(o pedido 187) **...e o {id} a recebe do MOLDE**: a Afterimage esta nas `dadas` dele (a vocacao so a sorteia)",
						  m != null && Array.IndexOf(m.Dadas, PathDoZanzoken) >= 0, m == null ? "sem molde" : string.Join(", ", m.Dadas));
		}
		// (2026-11-01, o pedido 210) a cadeia ganhou os tres da saga Saiyajin (Raditz, Nappa e Vegeta): nove chefes, o Cell Jr. e o Bills
		// (2026-11-01, o pedido 214) ...e os seis Saibamen que o Nappa planta: quinze chefes, o Cell Jr. e o Bills
		// (2026-11-05, o pedido 230) ...e o Cui e as cinco Forcas Ginyu na saga do Freeza: vinte e um chefes, o Cell Jr. e o Bills
		// (2026-11-13, o pedido 232) ...e o Pui Pui e o Dabura na saga do Boo: vinte e tres chefes, o Cell Jr. e o Bills (o Babidi nao e chefe de
		// elo nenhum: quem o poe no mundo e o Fat Boo, e ele fica fora desta regua)
		// (2026-12-17, o pedido 421) O Yakon vem entre o Pui Pui e o Dabura.
		AfirmarCh("(o pedido 187) ...e sao todos: os vinte e quatro chefes da cadeia (os seis do DM, os tres da saga Saiyajin, os seis Saibamen do "
				  + "Nappa, o Cui com as cinco Forcas Ginyu, o Pui Pui, o Yakon e o Dabura da nave do Babidi), o Cell Jr. e o Bills",
				  moldes.Count == 26 && moldes.Contains("yakon"), string.Join(", ", moldes));
		AfirmarCh("389a. (o pedido 389) O VOO DE TODOS OS CHEFES DE SAGA, incluindo Raditz e os seis Saibamen, chega ao cerebro",
				  semVoo.Count == 0, $"sem voo: {string.Join(", ", semVoo)}");
	}

	// =====================================================================
	// H) A HORA DO CHEFE
	// =====================================================================
	/// <summary>Um chefe de saga de bancada no degrau pedido, NOCAUTEADO -- o instante em que o dono o matou.</summary>
	private ServerPlayer? ChefeCaidoNoDegrau(string moldeId, int degrau, ulong semente)
	{
		MoldeDeNpc? molde = _moldes!.Get(moldeId);
		ServerPlayer? npc = molde == null ? null : NascerNpc(moldeId, ZonaDaBancadaDeProjetil, TerraFirmeG12(16), semente);
		if (npc?.Papel == null) return null;
		ArmarComoChefeDeSaga(npc, molde!);
		npc.Papel.Estagio = degrau;
		EntrarNoDegrau(npc, cura: 0, anunciar: false);
		npc.Combate.Nocautear(30);
		return npc;
	}

	private void AHoraDoChefe()
	{
		GD.Print("[chefes] -- H) a hora do chefe: o Freeza nao morre antes da forma final (dono, 2026-10-18) --");
		ServerPlayer? freeza = ChefeCaidoNoDegrau("freeza_namek", 2, 9_720);
		if (freeza?.Papel == null) { AfirmarCh("(montagem) o Freeza de Namek nasce como chefe de saga, na forma 3, nocauteado", false); return; }
		int formas = freeza.Papel.Molde.Estagios.Length;
		AfirmarCh("(montagem) o Freeza de Namek nasce como chefe de saga, na forma 3 de " + formas + ", nocauteado",
				  freeza.Papel.Estagio == 2 && freeza.Ficha.KO, $"forma {freeza.Papel.Estagio + 1}; caido {freeza.Ficha.KO}");

		EscutaDoRoteiro = [];
		bool morreu = freeza.Combate.Morrer();
		List<(int Quem, string Texto)> anunciou = EscutaDoRoteiro;
		EscutaDoRoteiro = null;
		bool inteiro = freeza.Combate.Corpo.Partes.All(p => !p.Decepado && p.Vida >= p.VidaMax - 1e-6);
		AfirmarCh("**O FREEZA NAO MORRE ANTES DA HORA** (*\"ao o jogo detectar q o vilao morreu ele deveria iniciar a cinematica de transformaçao e "
				  + "recuperar toda a vida\"*): o golpe letal na forma 3, caido, vira a FORMA 4 -- com o anuncio dela --, de pe e com a vida inteira",
				  !morreu && !freeza.Ficha.dead && !freeza.Ficha.KO && freeza.Papel.Estagio == 3 && inteiro && anunciou.Any(a => a.Texto.Contains("Forma 4")),
				  $"morreu {morreu}; forma {freeza.Papel.Estagio + 1}; caido {freeza.Ficha.KO}; inteiro {inteiro}; anuncios: {string.Join(" | ", anunciou.Select(a => a.Texto))}");

		// NA FORMA FINAL ELE MORRE -- o fim que a saga espera.
		freeza.Papel.Estagio = formas - 1;
		EntrarNoDegrau(freeza, cura: 0, anunciar: false);
		freeza.Combate.Nocautear(30);
		bool morreuNoFim = freeza.Combate.Morrer();
		AfirmarCh("...e na FORMA FINAL ele morre (o fim que a saga espera)", morreuNoFim && freeza.Ficha.dead, $"morreu {morreuNoFim}");
		RemoverNpc(freeza);

		// O CELL MORRE EM QUALQUER FORMA -- o dono: *"menos o cell"*.
		ServerPlayer? cell = ChefeCaidoNoDegrau("cell", 0, 9_721);
		bool cellMorreu = cell != null && cell.Combate.Morrer();
		AfirmarCh("...e o CELL morre na forma imperfeita, que tem forma por vir (*\"menos o cell\"*)",
				  cell?.Papel is { } pc && pc.GatilhoAtual >= 0 && cellMorreu, $"morreu {cellMorreu}");
		if (cell != null) RemoverNpc(cell);

		ServerPlayer? deAntes = ChefeCaidoNoDegrau("freeza_namek", 2, 9_722);
		ChefeMorreAntesDaHoraDeTeste = true;
		bool morreuAntes;
		try { morreuAntes = deAntes != null && deAntes.Combate.Morrer(); }
		finally { ChefeMorreAntesDaHoraDeTeste = false; }
		AfirmarCh("(defeito injetado: o chefe morre em qualquer forma, o jogo de antes) o Freeza morre na forma 3 -- a regua de cima REPROVA",
				  morreuAntes && deAntes!.Papel!.Estagio == 2, $"morreu {morreuAntes}");
		if (deAntes != null) RemoverNpc(deAntes);
	}

	// =====================================================================
	// L) O CHEFE DE SAGA MATA (dono, 2026-10-18)
	// =====================================================================
	/// <summary>
	/// *"faça os chefes das sagas sempre estarem no modo letal, pq eles so estavam nocauteando e nao matando"*. O Freeza de Namek pelo nascimento
	/// de PRODUCAO da saga (`NascerChefeDaSaga`), uma vitima ao lado dele, nocauteada, e o tique de producao da luta: ele vai ate ela e a mata.
	/// Contra-exemplos: o chefe nao-letal (o jogo de antes) e o letal que larga o caido (a IA de antes) -- nos dois a vitima fica viva.
	/// </summary>
	private void OChefeDeSagaMata()
	{
		GD.Print("[chefes] -- L) o chefe de saga luta pra matar (dono, 2026-10-18) --");
		EloDaSaga? elo = Array.Find(_cadeia, e => e.Chefes.Any(c => c.Molde == "freeza_namek"));
		if (elo == null) { AfirmarCh("(montagem) a cadeia tem a saga do Freeza de Namek", false); return; }

		// UMA LUTA: o chefe pelo nascimento de producao, a vitima a dois tiles dele, nocauteada, e ate 20 s de tique de producao. Devolve se ela morreu.
		//
		// (2026-10-22) SEM AS ATIVAS DA RACA: o Freeza virou Frost Demon Mutante, e a execucao do Ruthless Mind tambem acaba com o caido -- ela
		// entra ANTES do golpe letal do plano (`Cerebro.ExecutaOAlvo`, antes do `Finaliza`) e nao pergunta pelo "letal que larga o caido". Esta
		// familia mede o golpe letal do PLANO; a execucao do Freeza tem a prova dela na `--iaraciaisteste` (familia E).
		(bool Letal, bool Morreu, string Porque) Luta(ulong semente)
		{
			AtivasRaciaisNaIa.IaSemAtivasDeTeste = true;
			SagasLimpas();
			(_, _, EstadoDoChefe ec) = SagaComOChefeNoMundo(elo.Id, "freeza_namek");
			if (!_players.TryGetValue(ec.Corpo, out ServerPlayer? freeza) || freeza.Papel == null) return (false, false, "o chefe nao nasceu");
			// (2026-12-15, o pedido 389) Mesmo com voo, os dois corpos precisam de chao. O nascimento so garante a casa do chefe.
			var mapa = MapaDaZonaOuCatalogo(freeza.Zone)!;
			bool Livre(int x, int y) => mapa.ServeDeChao(x, y) && mapa.ServeDeChao(x + 1, y) && mapa.ServeDeChao(x + 2, y)
				&& !NaZonaSeguraDoNascimento(freeza.Zone, mapa.CentroDaCelula(x, y))
				&& !NaZonaSeguraDoNascimento(freeza.Zone, mapa.CentroDaCelula(x + 2, y));
			bool chao = Livre((int)(freeza.Pos.X / ZoneCollision.TileSize), (int)(freeza.Pos.Y / ZoneCollision.TileSize));
			for (int y = 12; y < mapa.Height - 12 && !chao; y++)
				for (int x = 12; x < mapa.Width - 14; x++)
					if (Livre(x, y)) { freeza.Pos = mapa.CentroDaCelula(x, y); chao = true; break; }
			AfirmarCh($"(montagem {semente}) ha chao entre o chefe e a vitima a dois tiles", chao);

			ServerPlayer vitima = Forjar("Vitima do Freeza", freeza.Pos, 1_000);
			ZoneList(vitima.Zone.Hash).Remove(vitima);
			vitima.Zone = freeza.Zone;
			vitima.Pos = freeza.Pos + new Vec2(2 * ZoneCollision.TileSize, 0);
			ZoneList(vitima.Zone.Hash).Add(vitima);
			freeza.Papel.PresaDoRoteiro = vitima.Id;
			vitima.Combate.Nocautear(60);
			string porque = "";
			for (int i = 0; i < 20 * 30 && !vitima.Ficha.dead; i++)
			{
				TiqueDaLutaDeChefe(i);
				if (freeza.Cerebro?.Porque is { Length: > 0 } p) porque = p;
			}
			(bool, bool, string) r = (freeza.Combate.Letal, vitima.Ficha.dead, porque);
			AtivasRaciaisNaIa.IaSemAtivasDeTeste = false;
			RemoverNpc(freeza);
			RemoverNpc(vitima);
			LimparEmbatesDaBancada();
			SagasLimpas();
			return r;
		}

		(bool letal, bool morreu, string porque) = Luta(9_740);
		AfirmarCh("**O CHEFE DE SAGA NASCE NO MODO LETAL** (*\"faça os chefes das sagas sempre estarem no modo letal\"*): o Freeza de Namek, pelo "
				  + "nascimento de producao da saga", letal, $"letal {letal}");
		AfirmarCh("**...E MATA** (*\"eles so estavam nocauteando e nao matando\"*): com a vitima nocauteada ao lado, ele nao a larga -- vai ate ela "
				  + "e o golpe letal a mata", morreu, $"morreu {morreu}; ultima decisao \"{porque}\"");

		ChefeNaoLetalDeTeste = true;
		(bool Letal, bool Morreu, string Porque) semLetal;
		try { semLetal = Luta(9_741); }
		finally { ChefeNaoLetalDeTeste = false; }
		AfirmarCh("(defeito injetado: o chefe nao-letal, o jogo de antes) a vitima nocauteada sobrevive aos 20 s -- a regua de cima REPROVA",
				  !semLetal.Morreu, $"morreu {semLetal.Morreu}");

		Jandirus.Core.Ai.Cerebro.LetalLargaOCaidoDeTeste = true;
		(bool Letal, bool Morreu, string Porque) largando;
		try { largando = Luta(9_742); }
		finally { Jandirus.Core.Ai.Cerebro.LetalLargaOCaidoDeTeste = false; }
		AfirmarCh("(defeito injetado: o letal que larga o caido, a IA de antes) mesmo letal, ele para em cima da vitima e ela sobrevive -- a regua REPROVA",
				  !largando.Morreu, $"morreu {largando.Morreu}; ultima decisao \"{largando.Porque}\"");
	}

	// =====================================================================
	// R) RESETAR UMA SAGA
	// =====================================================================
	/// <summary>
	/// (2026-10-18) O verb de admin lista as sagas e reseta a do Freeza de Namek, com o Freeza morto na forma 3. (2026-12-09, o pedido 352) O
	/// RESET CONFERE O MARCO -- o dono: *"faca o botao de adm de resetar as sagas checar se alguem bateu o milestone, pq as vezes alguem acha
	/// um bug de ganhar bp, da o gatilho da saga ai eu reseto o personagem mas mesmo resetando a saga os viloes voltam a spawnar pq ela so
	/// recomeca"*. Cada regua, com o defeito que a reprova:
	///   R2.  alguem no jogo acima do marco: a saga recomeca do marco, como antes, e o admin le quem (sem o `ConferirMarcos` do reset ela dormiria).
	///   R2c. o caso de 2026-10-18: quem disparou a saga de Namek na Terra continua acima do marco EM NAMEK -- o registro dele fica e ela
	///        recomeca (com o registro apagado sempre, ela dormiria).
	///   R2b. o marco contado num planeta nao se acha no disco (sem a linha do `GatilhoNoPlaneta`, o personagem gravado a dispararia).
	///   R1.  O BUG DO DONO: a do Boo disparada pelo bug, o heroi resetado, a saga resetada -- ela dorme, sem a nave, e passados os dias ninguem
	///        chega; um personagem gravado ABAIXO do marco nao conta. Contra: `ResetSoRecomecaDeTeste` (o reset de antes).
	///   R1b. o registro da saga seguinte, escrito pelo mesmo bug, cai junto (senao o Boo viria pelo registro quando o Cell acabasse).
	///   R3c. quem esta no jogo vem antes do disco (sem a pergunta ao corpo antes do disco, o registro seria o do personagem gravado), e a saga
	///        espera a vez dela na cadeia.
	///   R3a. quem bateu o marco e saiu do jogo continua valendo -- um personagem da MESMA conta do heroi, noutra vaga: o registro e dele, o admin
	///        le quem e, e a saga comeca na vez dela. Contra: `ResetSemODiscoDeTeste`.
	///   R3g. resetar OUTRA saga nao derruba o registro de quem saiu do jogo e continua acima do marco.
	///   R3h. o registro de quem saiu do jogo cai quando a copia gravada dele nao passa mais do marco (o admin a resetou).
	///   R3b. a copia do disco de quem esta no jogo nao conta (o ultimo salvamento, com o BP que o admin tirou). Contra:
	///        `DiscoContaQuemEstaNoJogoDeTeste`.
	///   R3d. a raca do marco vale no disco (o Freeza no Vegeta: o humano gravado nao o traz, o Saiyajin traz).
	///   R3f. a conta banida nao conta no disco.
	///   R5.  as falas novas tem ingles (o `lingua-en.json`): quem passou do marco, o "marco batido por", a dica do botao e o comando.
	/// </summary>
	private void ResetarUmaSaga(ServerPlayer pl)
	{
		GD.Print("[chefes] -- R) resetar uma saga pelo verb de admin (dono, 2026-10-18), conferindo o marco (o pedido 352) --");
		if (Array.Find(_cadeia, e => e.Chefes.Any(c => c.Molde == "freeza_namek")) is not { } elo
			|| Array.Find(_cadeia, e => e.Id == "cell") is not { } cell || Array.Find(_cadeia, e => e.Id == "boo") is not { } boo
			|| Array.Find(_cadeia, e => e.GatilhoRaca.Length > 0 && !e.GatilhoNoPlaneta) is not { } vegeta)
		{
			AfirmarCh("(montagem) a cadeia tem as sagas do Freeza de Namek, do Cell, do Boo e uma com marco de raca fora de planeta", false);
			return;
		}
		AccountSave? contaDoHeroi = pl.Peer != null && _contas.TryGetValue(pl.Peer, out AccountSave? daMesa) ? daMesa : null;
		AfirmarCh("(montagem) o heroi do reset esta vivo, e jogador, e a conta dele esta na memoria do servidor (o marco so conta quem esta vivo e "
				  + "joga; a outra vaga da conta e a do personagem gravado)", !pl.Ficha.dead && EhJogador(pl) && contaDoHeroi != null);
		double bpDeVolta = pl.Ficha.BP;
		ZoneKey zonaDeVolta = pl.Zone;
		Vec2 posDeVolta = pl.Pos;
		ZoneKey ondeContaNamek = ZoneKey.Premade(elo.OndeContaOMarco);
		ZoneKey planetaDeNamek = ZoneKey.Premade(elo.Planeta);
		const string HeroiDoDisco = "Heroi do Disco";
		int vagaDoAlt = pl.Slot == 1 ? 2 : 1;
		CharacterSave? altDeAntes = contaDoHeroi?.Slots[vagaDoAlt];

		// A CADEIA ABERTA ATE O ELO: os de antes vencidos -- ou, com `aindaContando`, o de logo antes ainda contando os dias (o chefe dele a 99
		// dias), e o elo esperando a vez dele
		void ACadeiaAte(EloDaSaga ate, bool aindaContando)
		{
			int indice = Array.IndexOf(_cadeia, ate);
			for (int j = 0; j < indice; j++)
				if (_sagas.Do(_cadeia[j].Id) is { } vencido) { vencido.Disparou = true; vencido.Fase = FaseDaSaga.Vencida; vencido.Chefes.Clear(); }
			if (aindaContando && indice > 0 && _sagas.Do(_cadeia[indice - 1].Id) is { } esperando)
			{
				esperando.Fase = FaseDaSaga.Contando;
				esperando.Chefes.Add(new EstadoDoChefe { Molde = _cadeia[indice - 1].Chefes[0].Molde, DiasRestantes = 99, Bps = [1] });
			}
		}

		// A CONTA PLANTADA NO DISCO (a mesma do M): um personagem FORA do jogo com este BP ganho (o nascimento 0) -- ou vazia, com `nome` nulo
		void GravarAPlantada(string? nome, double bpGanho, string raca = "Human", bool banida = false)
		{
			if (_store == null) return;
			var plantada = new AccountSave { Conta = ContaPlantadaDosChefes, Banida = banida };
			if (nome != null)
				plantada.Slots[0] = new CharacterSave { Nome = nome, Raca = raca, Ficha = new Fighter { Race = raca, BP = bpGanho, bpDeNascimento = 0 } };
			_store.Gravar(plantada);
		}

		// O OUTRO PERSONAGEM DA CONTA DO HEROI, noutra vaga, FORA do jogo, com este BP ganho -- ou nenhum, com `nome` nulo. Pela conta em
		// memoria: o `Persistir` do heroi grava a conta inteira, e um personagem posto so no disco sumiria na proxima gravacao.
		void GravarOAlt(string? nome, double bpGanho)
		{
			if (_store == null || contaDoHeroi == null) return;
			contaDoHeroi.Slots[vagaDoAlt] = nome == null ? null
				: new CharacterSave { Nome = nome, Raca = "Human", Ficha = new Fighter { Race = "Human", BP = bpGanho, bpDeNascimento = 0 } };
			_store.Gravar(contaDoHeroi);
		}

		// O VERBO DO ADMIN, com o disco enxergando as contas da bancada (a plantada e a do heroi) -- o resto e a porta de producao
		List<string> Resetar(string id)
		{
			DiscoComAsBancadasDeTeste = true;
			try { return Ouvir(() => VerboDeAdmin(pl, "admin_saga_resetar", id)); }
			finally { DiscoComAsBancadasDeTeste = false; }
		}

		// O ELO DORMINDO DO ZERO, como numa cadeia nova: sem disparo, sem chefes, sem nave e sem registro de quem bateu o marco
		static bool DormindoDoZero(EstadoDoElo? e) =>
			e is { Disparou: false, Fase: FaseDaSaga.Adormecida, Chefes.Count: 0, TemNave: false, MarcoPeloGanho: false }
			&& e.MarcoBatidoPor.Length == 0 && e.MarcoBatidoComBp == 0;

		// O HEROI NO PLANETA ONDE O MARCO DE NAMEK E CONTADO (a Terra), com este BP
		void HeroiNaTerra(double bp)
		{
			if (!pl.Zone.Equals(ondeContaNamek)) MoveToZone(pl.Id, ondeContaNamek, PontoDeNascimento(ondeContaNamek));
			pl.Ficha.BP = bp;
		}

		// ALGUM DESTES CHEFES ESTA NO MUNDO?
		bool MoldesNoMundo(params string[] moldes) => ChefesNoMundo().Exists(ch => ch.Papel is { } papel && Array.IndexOf(moldes, papel.Molde.Id) >= 0);

		// O QUE O ADMIN LE
		static bool Leu(List<string> falas, string pedaco) => falas.Exists(f => f.Contains(pedaco, StringComparison.Ordinal));
		string QuemNoJogo(EloDaSaga e, string nome) => $"quem passou do marco da saga \"{e.Nome}\": {nome}, no jogo agora.";
		string QuemGravado(EloDaSaga e, string nome) => $"quem passou do marco da saga \"{e.Nome}\": {nome}, fora do jogo (o personagem gravado).";

		try
		{
			// ---- R0. O ESTADO "BUGADO" DO DONO: a saga em curso com o Freeza derrotado na forma 3, e ele ainda de pe num canto do mundo -- com a
			// cadeia aberta ate ela (desde o pedido 352 o reset a dispara pela pergunta do marco, e a cadeia e sequencial)
			SagasLimpas();
			GravarAPlantada(null, 0);
			GravarOAlt(null, 0);
			ACadeiaAte(elo, aindaContando: false);
			EstadoDoElo est = _sagas.Do(elo.Id) ?? new EstadoDoElo { Id = elo.Id };
			if (!_sagas.Elos.Contains(est)) _sagas.Elos.Add(est);
			ServerPlayer? sobra = ChefeCaidoNoDegrau("freeza_namek", 2, 9_723);
			est.Disparou = true;
			est.Fase = FaseDaSaga.EmCurso;
			est.Chefes.Clear();
			est.Chefes.Add(new EstadoDoChefe { Molde = "freeza_namek", Fase = FaseDoChefe.NoMundo, Degrau = 2, Corpo = sobra?.Id ?? 0 });

			EscutaDeEscolhas = [];
			Ouvir(() => VerboDeAdmin(pl, "admin_sagas", ""));
			List<string> itens = EscutaDeEscolhas.Find(e => e.Verbo == "admin_sagas").Itens ?? [];
			EscutaDeEscolhas = null;
			AfirmarCh("**O ADMIN VE AS SAGAS** (*\"adicione um verb pra adm q permite ele resetar uma saga\"*): a lista vai pelas escolhas, uma linha por "
					  + "saga com o id e o estado -- a do Freeza de Namek diz \"em curso\", com ele na forma 3",
					  itens.Count == _cadeia.Length
					  && itens.Any(i => i.StartsWith(elo.Id + "|", StringComparison.Ordinal) && i.Contains("em curso") && i.Contains("forma 3")),
					  string.Join(" || ", itens));

			// ---- R2. ALGUEM NO JOGO PASSOU DO MARCO (o heroi, na Terra, com o dobro): a saga recomeca do marco, como antes do pedido 352
			HeroiNaTerra(2 * elo.GatilhoBp);
			List<string> resetou = Resetar(elo.Id);
			pl.Ficha.BP = 1_000;
			EstadoDoElo? depois = _sagas.Do(elo.Id);
			bool sobraSaiu = sobra == null || !_players.ContainsKey(sobra.Id);
			AfirmarCh("**RESETAR A SAGA DO FREEZA DE NAMEK** (*\"pra eu poder resetar a do freeza de namek ja q ele morreu antes da hora\"*): o chefe que "
					  + "estava no mundo sai e -- com o heroi na Terra acima do marco (o pedido 352: o reset confere o marco) -- ela recomeca do marco, contando "
					  + "os dias, com todos a caminho na forma 1 (desde o pedido 230 o Cui pelos dias, e as Forcas Ginyu e o Freeza pela queda de quem vem "
					  + "antes); o registro do marco e o do heroi, e o admin le que quem passou do marco esta no jogo",
					  depois is { Disparou: true, Fase: FaseDaSaga.Contando } && depois.Chefes.Count == elo.Chefes.Length
					  && depois.Chefes.All(c => c.Fase == FaseDoChefe.ACaminho && c.Degrau == 0 && (c.DiasRestantes > 0 || ChegaPelaQueda(elo, c))) && sobraSaiu
					  && depois.MarcoBatidoPor == pl.Name && Leu(resetou, "resetada") && Leu(resetou, "Agora: contando os dias")
					  && Leu(resetou, QuemNoJogo(elo, pl.Name)),
					  $"fase {depois?.Fase}; chefes {string.Join(", ", depois?.Chefes.Select(c => $"{c.Molde} {c.Fase} {c.DiasRestantes}d") ?? [])}; "
					  + $"o de antes saiu {sobraSaiu}; registro '{depois?.MarcoBatidoPor}'; " + string.Join(" | ", resetou));

			// ---- R2c. O CASO DE 2026-10-18 (o Freeza de Namek morto antes da hora): o heroi dispara a saga de Namek na Terra -- o registro e dele --,
			// vai pra Namek com o dobro do marco, e o admin reseta a saga. Quem a disparou continua acima do marco (em Namek, fora do planeta onde o
			// marco e contado): o registro fica, e ela recomeca do marco
			SagasLimpas();
			ACadeiaAte(elo, aindaContando: false);
			HeroiNaTerra(2 * elo.GatilhoBp);
			ConferirMarcos();   // o disparo de verdade
			bool disparouNaTerra = _sagas.Do(elo.Id) is { Disparou: true, Fase: FaseDaSaga.Contando } naTerra && naTerra.MarcoBatidoPor == pl.Name;
			MoveToZone(pl.Id, planetaDeNamek, PontoDeNascimento(planetaDeNamek));
			bool emNamek = pl.Zone.Equals(planetaDeNamek);
			List<string> deNamek = Resetar(elo.Id);
			EstadoDoElo? namekDeNovo = _sagas.Do(elo.Id);
			AfirmarCh("**...E QUEM DISPAROU A SAGA DE NAMEK CONTINUA VALENDO EM NAMEK** (o pedido 352; o caso de 2026-10-18, *\"resetar a do freeza de "
					  + "namek ja q ele morreu antes da hora\"*): o heroi a disparou na Terra e foi pra Namek com o dobro do marco -- o reset deixa o "
					  + "registro dele, ela recomeca do marco contando os dias, e o admin le que quem passou do marco esta no jogo",
					  disparouNaTerra && emNamek && namekDeNovo is { Disparou: true, Fase: FaseDaSaga.Contando } && namekDeNovo.MarcoBatidoPor == pl.Name
					  && Leu(deNamek, QuemNoJogo(elo, pl.Name)),
					  $"disparou na Terra {disparouNaTerra}; em Namek {emNamek}; agora {namekDeNovo?.Fase}, registro '{namekDeNovo?.MarcoBatidoPor}'; "
					  + string.Join(" | ", deNamek));

			// ---- R2b. O MARCO DE UM PLANETA NAO SE ACHA NO DISCO: o heroi na Terra passa do marco de Namek e a saga dispara (o bug); o admin o reseta
			// e reseta a saga, e o unico acima do marco e um personagem GRAVADO -- fora do jogo, ele nao esta na Terra agora
			SagasLimpas();
			ACadeiaAte(elo, aindaContando: false);
			HeroiNaTerra(2 * elo.GatilhoBp);
			ConferirMarcos();   // O BUG
			bool armouNamek = _sagas.Do(elo.Id) is { Disparou: true, Fase: FaseDaSaga.Contando } namekArmada && namekArmada.MarcoBatidoPor == pl.Name;
			pl.Ficha.BP = 1_000;   // O ADMIN RESETA O PERSONAGEM
			GravarAPlantada("Viajante do Disco", 2 * elo.GatilhoBp);
			List<string> dormiu = Resetar(elo.Id);
			EstadoDoElo? namekDepois = _sagas.Do(elo.Id);
			AfirmarCh("**...E O MARCO DE UM PLANETA NAO SE ACHA NO DISCO** (o pedido 352, a regra da auditoria do boot): o heroi na Terra dispara a saga de "
					  + "Namek; o admin o reseta e reseta a saga -- o unico acima do marco e um personagem gravado, fora do jogo (e fora da Terra): ela volta a "
					  + "dormir, e o admin le \"ninguem bateu o marco\"",
					  armouNamek && DormindoDoZero(namekDepois) && Leu(dormiu, "Agora: adormecida (ninguém bateu o marco)"),
					  $"armou {armouNamek}; agora {namekDepois?.Fase}, disparou {namekDepois?.Disparou}, registro '{namekDepois?.MarcoBatidoPor}'; "
					  + string.Join(" | ", dormiu));

			// ---- R1. O BUG DO DONO, na saga do Boo (a que tem nave): o heroi passa do marco pelo bug e a saga dispara (contando os dias, a nave na
			// Terra); o admin reseta o heroi e reseta a saga -- e ninguem, no jogo ou no disco, passou do marco (o gravado esta ABAIXO dele)
			int diasDoBoo = boo.Chefes.Max(ch => Math.Max(ch.DiasMin, ch.DiasMax)) + 1;
			string anuncioDoBoo = boo.AnuncioDoMarco.Split("{dias}")[0];
			(bool Armou, bool Dormiu, bool Chegaram, bool OuviuOMarco, string Detalhe) OBugDoBoo()
			{
				SagasLimpas();
				ACadeiaAte(boo, aindaContando: false);
				GravarAPlantada("Fraco do Disco", 1_000);   // abaixo do marco: nao conta
				pl.Ficha.BP = 2 * boo.GatilhoBp;
				ConferirMarcos();   // O BUG
				bool armou = _sagas.Do(boo.Id) is { Disparou: true, Fase: FaseDaSaga.Contando, TemNave: true } booArmado
							 && booArmado.MarcoBatidoPor == pl.Name && NaveDaSagaDeTeste(boo.Id) != null;
				pl.Ficha.BP = 1_000;   // O ADMIN RESETA O PERSONAGEM
				List<string> ouvidoNoMundo = [];
				double ceuDeAntes = _adiantoDoCeu;
				EscutaDasSagas = ouvidoNoMundo;
				try
				{
					List<string> disse = Resetar(boo.Id);
					bool naHora = DormindoDoZero(_sagas.Do(boo.Id)) && NaveDaSagaDeTeste(boo.Id) == null
								  && Leu(disse, "Agora: adormecida (ninguém bateu o marco)");
					// OS DIAS PASSAM pela manivela do ceu (a virada de producao): quem estivesse a caminho chegaria
					for (int dia = 0; dia < diasDoBoo; dia++) AvancarUmDia();
					bool noFim = DormindoDoZero(_sagas.Do(boo.Id));
					return (armou, naHora && noFim, EtapaDaNave422() == "pui_pui" || MoldesNoMundo("pui_pui", "yakon", "dabura"),
							ouvidoNoMundo.Exists(t => t.StartsWith(anuncioDoBoo, StringComparison.Ordinal)),
							$"armou {armou}; dormindo na hora {naHora}, depois de {diasDoBoo} dias {noFim}; registro '{_sagas.Do(boo.Id)?.MarcoBatidoPor}'; "
							+ string.Join(" | ", disse));
				}
				finally
				{
					EscutaDasSagas = null;
					_adiantoDoCeu = ceuDeAntes;
				}
			}
			var bug = OBugDoBoo();
			AfirmarCh("**O RESET CONFERE O MARCO** (o pedido 352, *\"mesmo resetando a saga os viloes voltam a spawnar pq ela so recomeca, o jogo n checa se "
					  + "alguem bateu os reqs, oq deveria acontecer\"*): o heroi dispara a saga do Boo pelo bug; o admin o reseta e reseta a saga -- ninguem, no "
					  + "jogo ou no disco (o personagem gravado esta abaixo do marco), passou dele: ela volta a dormir como numa cadeia nova, a nave sai da "
					  + $"Terra, o admin le \"ninguem bateu o marco\", o mundo nao ouve o anuncio de novo e, passados {diasDoBoo} dias, ninguem chega",
					  bug.Armou && bug.Dormiu && !bug.Chegaram && !bug.OuviuOMarco,
					  $"chegaram {bug.Chegaram}; ouviu o anuncio {bug.OuviuOMarco}; {bug.Detalhe}");
			ResetSoRecomecaDeTeste = true;
			(bool Armou, bool Dormiu, bool Chegaram, bool OuviuOMarco, string Detalhe) soRecomeca;
			try { soRecomeca = OBugDoBoo(); }
			finally { ResetSoRecomecaDeTeste = false; }
			foreach (ServerPlayer ch in ChefesNoMundo()) RemoverNpc(ch);
			TirarANaveDoElo(boo);
			_observadoresDaSaga.Clear();
			_esperaNaFila.Clear();
			_cenasDePodNaFila.Clear();
			AfirmarCh("   CONTRA-EXEMPLO (o reset que so recomeca, o jogo de antes): a saga voltaria a contar os dias, com o anuncio de novo, e no dia 7 o Pui "
					  + "Pui estaria disponivel na nave -- a regua de cima reprovaria",
					  soRecomeca.Armou && !soRecomeca.Dormiu && soRecomeca.OuviuOMarco && soRecomeca.Chegaram,
					  $"chegaram {soRecomeca.Chegaram}; ouviu o anuncio {soRecomeca.OuviuOMarco}; {soRecomeca.Detalhe}");

			// ---- R1b. O BUG ESCREVE O REGISTRO DE TODA SAGA QUE AINDA NAO COMECOU: o heroi passa do marco do Boo com a cadeia aberta ate o Cell -- o
			// Cell dispara, e o registro do Boo e dele, esperando a vez; o admin reseta o heroi e a saga do Cell
			SagasLimpas();
			ACadeiaAte(cell, aindaContando: false);
			GravarAPlantada(null, 0);
			pl.Ficha.BP = 2 * boo.GatilhoBp;
			ConferirMarcos();   // O BUG
			bool escreveuOsDois = _sagas.Do(cell.Id) is { Disparou: true } && _sagas.Do(boo.Id) is { Disparou: false } booEsperando
								  && booEsperando.MarcoBatidoPor == pl.Name;
			pl.Ficha.BP = 1_000;   // O ADMIN RESETA O PERSONAGEM
			List<string> doCell = Resetar(cell.Id);
			EstadoDoElo? booDepois = _sagas.Do(boo.Id);
			AfirmarCh("**...E O REGISTRO DAS SAGAS SEGUINTES CAI JUNTO** (o pedido 352): o bug do heroi dispara o Cell e deixa o registro do Boo esperando "
					  + "a vez; o admin reseta o heroi e a saga do Cell -- o Cell volta a dormir, e o registro do Boo, de quem nao passa mais do marco, cai "
					  + "(senao o Boo viria pelo registro quando o Cell acabasse)",
					  escreveuOsDois && DormindoDoZero(_sagas.Do(cell.Id)) && booDepois is { Disparou: false } && booDepois.MarcoBatidoPor.Length == 0,
					  $"o bug escreveu os dois {escreveuOsDois}; Cell {_sagas.Do(cell.Id)?.Fase}; registro do Boo '{booDepois?.MarcoBatidoPor}'; "
					  + string.Join(" | ", doCell));
			foreach (ServerPlayer ch in ChefesNoMundo()) RemoverNpc(ch);

			// ---- R3c, R3a e R3g. QUEM ESTA NO JOGO VEM ANTES DO DISCO, E QUEM BATEU O MARCO E SAIU DO JOGO CONTINUA VALENDO. A saga do Cell com a
			// cadeia esperando (o Freeza de Namek contando os dias) e, na outra vaga da conta do heroi, um personagem GRAVADO acima do marco
			List<string> respostaDoGravado = [];   // o que o admin le no reset que acha o personagem gravado (a regua do ingles, a R5)
			(string NoJogo, bool Esperou, string DoDisco, bool LeuODisco, bool LeuQuem, string DepoisDeNamek, bool NaVez, string Detalhe) OMarcoDeQuemSaiu()
			{
				SagasLimpas();
				ACadeiaAte(cell, aindaContando: true);
				GravarAPlantada(null, 0);
				GravarOAlt(HeroiDoDisco, 2 * cell.GatilhoBp);
				// R3c: o heroi no jogo, acima do marco tambem -- o registro e dele, e a saga espera a vez
				pl.Ficha.BP = 2 * cell.GatilhoBp;
				List<string> comOHeroi = Resetar(cell.Id);
				string noJogo = _sagas.Do(cell.Id)!.MarcoBatidoPor;
				bool esperou = _sagas.Do(cell.Id) is { Disparou: false, Fase: FaseDaSaga.Adormecida };
				// R3a: o admin reseta o heroi (o bug) e a saga de novo -- o registro passa ao personagem gravado, e a saga espera a vez dela
				pl.Ficha.BP = 1_000;
				List<string> semOHeroi = Resetar(cell.Id);
				respostaDoGravado = semOHeroi;
				EstadoDoElo doCell = _sagas.Do(cell.Id)!;
				string doDisco = doCell is { Disparou: false, Fase: FaseDaSaga.Adormecida } ? doCell.MarcoBatidoPor : $"(fase {doCell.Fase})";
				bool leu = Leu(semOHeroi, $"Agora: adormecida (marco batido por {HeroiDoDisco}, espera a vez na cadeia)");
				bool leuQuem = Leu(semOHeroi, QuemGravado(cell, HeroiDoDisco));
				// R3g: o admin reseta OUTRA saga (a de Namek, contando os dias) -- o registro do Cell, de quem saiu do jogo e continua acima do
				// marco, fica
				List<string> deNamekAgora = Resetar(elo.Id);
				string depoisDeNamek = doCell.MarcoBatidoPor;
				// A VEZ DELA: o Freeza de Namek vencido, e a pergunta de producao dispara a saga pelo registro
				EstadoDoElo namek = _sagas.Do(elo.Id)!;
				namek.Disparou = true;
				namek.Fase = FaseDaSaga.Vencida;
				namek.Chefes.Clear();
				ConferirMarcos();
				bool naVez = doCell is { Disparou: true, Fase: FaseDaSaga.Contando or FaseDaSaga.EmCurso };
				foreach (ServerPlayer ch in ChefesNoMundo()) RemoverNpc(ch);
				return (noJogo, esperou, doDisco, leu, leuQuem, depoisDeNamek, naVez,
						string.Join(" | ", comOHeroi) + " || " + string.Join(" | ", semOHeroi) + " || " + string.Join(" | ", deNamekAgora));
			}
			var deQuemSaiu = OMarcoDeQuemSaiu();
			AfirmarCh("**...E QUEM ESTA NO JOGO VEM ANTES DO DISCO** (o pedido 352): com o heroi no jogo acima do marco do Cell e um personagem gravado acima "
					  + "dele tambem, o registro que o reset deixa e o do heroi -- e a saga espera a vez dela (o Freeza de Namek ainda contando os dias)",
					  deQuemSaiu.NoJogo == pl.Name && deQuemSaiu.Esperou, $"registro '{deQuemSaiu.NoJogo}'; esperou {deQuemSaiu.Esperou}; {deQuemSaiu.Detalhe}");
			AfirmarCh("**...E QUEM BATEU O MARCO E SAIU DO JOGO CONTINUA VALENDO** (o pedido 352, como na auditoria do boot): o admin reseta o heroi e a saga "
					  + "do Cell com a cadeia esperando -- o registro passa ao personagem gravado acima do marco (o da outra vaga da conta do heroi), o "
					  + $"admin le \"marco batido por {HeroiDoDisco}\" e que ele esta fora do jogo, e a saga comeca na vez dela (o Freeza de Namek vencido)",
					  deQuemSaiu.DoDisco == HeroiDoDisco && deQuemSaiu.LeuODisco && deQuemSaiu.LeuQuem && deQuemSaiu.NaVez,
					  $"registro '{deQuemSaiu.DoDisco}'; o admin leu {deQuemSaiu.LeuODisco}/{deQuemSaiu.LeuQuem}; na vez dela {deQuemSaiu.NaVez}; {deQuemSaiu.Detalhe}");
			AfirmarCh("**...E RESETAR OUTRA SAGA NAO DERRUBA ESSE REGISTRO** (o pedido 352): o admin reseta a saga de Namek -- o registro do Cell, de quem "
					  + "saiu do jogo e continua acima do marco, fica",
					  deQuemSaiu.DepoisDeNamek == HeroiDoDisco, $"registro do Cell depois do reset de Namek '{deQuemSaiu.DepoisDeNamek}'");

			// ---- R5. AS FALAS NOVAS TEM INGLES (o `lingua-en.json`), como o admin as le: quem passou do marco no jogo (o R2) e fora dele (o R3a),
			// o "marco batido por" dentro da resposta do reset (o antes e o agora do R3a), a resposta do reset COM chefes tirados (a
			// `FraseDoReset`: o molde de antes, "Agora: {2}{3}", deixava o agora em portugues) -- e a dica do botao do cartao Sagas e o
			// comando de chat
			var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string Fala(List<string> falas, string pedaco) => falas.Find(f => f.Contains(pedaco, StringComparison.Ordinal)) ?? "";
			(string Pt, string En)[] falas352 =
			[
				(Fala(resetou, "quem passou do marco"), $"who passed the milestone of saga \"{ingles.Traduzir(elo.Nome)}\": {pl.Name}, in the game now."),
				(Fala(respostaDoGravado, "quem passou do marco"),
				 $"who passed the milestone of saga \"{ingles.Traduzir(cell.Nome)}\": {HeroiDoDisco}, offline (the saved character)."),
				(Fala(respostaDoGravado, "resetada"),
				 $"saga \"{ingles.Traduzir(cell.Nome)}\" reset. Was: dormant (milestone hit by {pl.Name}, waiting for its turn in the chain). Now: "
				 + $"dormant (milestone hit by {HeroiDoDisco}, waiting for its turn in the chain)."),
				// o reset COM chefes no mundo (o do bug do dono): a frase do servidor, a mesma que o admin le
				(FraseDoReset(cell.Nome, 2, "em curso", "adormecida (ninguém bateu o marco)"),
				 $"saga \"{ingles.Traduzir(cell.Nome)}\" reset (bosses removed from the world: 2). Was: in progress. "
				 + "Now: dormant (no one has hit the milestone)."),
				($"tira os chefes e confere o marco da saga \"{cell.Id}\"", $"removes the bosses and checks the milestone of saga \"{ingles.Traduzir(cell.Id)}\""),
				("Tira os chefes de uma saga e confere o marco de novo.", "Removes a saga's bosses and checks its milestone again."),
			];
			AfirmarCh("(352) AS FALAS NOVAS TEM INGLES (o `lingua-en.json`): quem passou do marco, no jogo e fora dele, o \"marco batido por\" na resposta "
					  + "do reset (com chefes tirados e sem), a dica do botao de resetar e o comando de chat",
					  falas352.All(f => f.Pt.Length > 0 && ingles.Traduzir(f.Pt) == f.En),
					  string.Join(" | ", falas352.Select(f => $"'{ingles.Traduzir(f.Pt)}'")));

			ResetSemODiscoDeTeste = true;
			(string NoJogo, bool Esperou, string DoDisco, bool LeuODisco, bool LeuQuem, string DepoisDeNamek, bool NaVez, string Detalhe) semODisco;
			try { semODisco = OMarcoDeQuemSaiu(); }
			finally { ResetSemODiscoDeTeste = false; }
			AfirmarCh("   CONTRA-EXEMPLO (o reset que so pergunta a quem esta no jogo): o registro ficaria vazio e a saga do Cell nao comecaria na vez dela -- a "
					  + "regua de cima reprovaria",
					  semODisco.DoDisco.Length == 0 && !semODisco.NaVez, $"registro '{semODisco.DoDisco}'; na vez dela {semODisco.NaVez}");

			// ---- R3h. QUEM BATEU O MARCO E SAIU DO JOGO FOI RESETADO NO DISCO: o registro do Cell e do personagem gravado; a copia dele volta aos
			// 1.000 e o admin reseta a saga -- o registro cai, e ela dorme
			SagasLimpas();
			ACadeiaAte(cell, aindaContando: true);
			GravarOAlt(HeroiDoDisco, 2 * cell.GatilhoBp);
			pl.Ficha.BP = 1_000;
			Resetar(cell.Id);
			bool registrou = _sagas.Do(cell.Id)!.MarcoBatidoPor == HeroiDoDisco;
			GravarOAlt(HeroiDoDisco, 1_000);   // A COPIA GRAVADA NAO PASSA MAIS DO MARCO
			List<string> semOGravado = Resetar(cell.Id);
			AfirmarCh("**...E O REGISTRO DE QUEM SAIU DO JOGO CAI QUANDO A COPIA GRAVADA NAO PASSA MAIS DO MARCO** (o pedido 352): o registro do Cell e "
					  + "do personagem gravado; a copia dele volta aos 1.000 e o admin reseta a saga -- ela volta a dormir, e o admin le \"ninguem bateu o marco\"",
					  registrou && DormindoDoZero(_sagas.Do(cell.Id)) && Leu(semOGravado, "Agora: adormecida (ninguém bateu o marco)"),
					  $"registrou {registrou}; agora {_sagas.Do(cell.Id)?.Fase}, registro '{_sagas.Do(cell.Id)?.MarcoBatidoPor}'; " + string.Join(" | ", semOGravado));
			GravarOAlt(null, 0);

			// ---- R3b. A COPIA DO DISCO DE QUEM ESTA NO JOGO NAO CONTA: o heroi dispara a saga do Cell pelo bug (os androides chegam na hora), o
			// salvamento grava o BP do bug, e o admin reseta o heroi -- o corpo dele e a ficha de verdade, e a copia do disco e de antes
			(bool CopiaVelha, bool Dormiu, string Registro, bool Disparou, string Detalhe) ACopiaVelha()
			{
				SagasLimpas();
				ACadeiaAte(cell, aindaContando: false);
				GravarAPlantada(null, 0);
				pl.Ficha.BP = 2 * cell.GatilhoBp;
				ConferirMarcos();   // O BUG
				Persistir(pl);   // o salvamento pega o BP do bug
				pl.Ficha.BP = 1_000;   // O ADMIN RESETA O PERSONAGEM -- e o disco fica com a copia de antes
				bool copiaVelha = _store?.Carregar(pl.Conta)?.Slots[pl.Slot] is { } gravado && BpGanhoProMarco(gravado.Ficha, gravado.Raca) >= cell.GatilhoBp;
				List<string> disseDoCell = Resetar(cell.Id);
				EstadoDoElo doCellAgora = _sagas.Do(cell.Id)!;
				bool dormiuOCell = DormindoDoZero(doCellAgora) && !MoldesNoMundo("androide_17", "androide_18")
								   && Leu(disseDoCell, "Agora: adormecida (ninguém bateu o marco)");
				(string registro, bool disparou) = (doCellAgora.MarcoBatidoPor, doCellAgora.Disparou);
				foreach (ServerPlayer ch in ChefesNoMundo()) RemoverNpc(ch);
				Persistir(pl);   // a copia do disco volta a ser a do corpo
				return (copiaVelha, dormiuOCell, registro, disparou, string.Join(" | ", disseDoCell));
			}
			var copia = ACopiaVelha();
			AfirmarCh("**...E A COPIA DO DISCO DE QUEM ESTA NO JOGO NAO CONTA** (o pedido 352): o heroi dispara a saga do Cell pelo bug, o salvamento grava "
					  + "o BP do bug e o admin o reseta -- quem esta no jogo conta pelo corpo: a saga volta a dormir, com os androides fora do mundo",
					  copia.CopiaVelha && copia.Dormiu, $"a copia velha no disco {copia.CopiaVelha}; registro '{copia.Registro}'; {copia.Detalhe}");
			DiscoContaQuemEstaNoJogoDeTeste = true;
			(bool CopiaVelha, bool Dormiu, string Registro, bool Disparou, string Detalhe) comACopia;
			try { comACopia = ACopiaVelha(); }
			finally { DiscoContaQuemEstaNoJogoDeTeste = false; }
			AfirmarCh("   CONTRA-EXEMPLO (o disco que conta quem esta no jogo): a copia do ultimo salvamento, com o BP do bug, poria o heroi no registro e a "
					  + "saga do Cell dispararia de novo -- a regua de cima reprovaria",
					  comACopia.CopiaVelha && comACopia.Registro == pl.Name && comACopia.Disparou,
					  $"registro '{comACopia.Registro}'; disparou {comACopia.Disparou}; {comACopia.Detalhe}");

			// ---- R3d. A RACA DO MARCO VALE NO DISCO: o Freeza no Vegeta so vem por um Saiyajin (ou mestico) -- um humano gravado com o dobro do marco
			// nao o traz; um Saiyajin gravado traz
			SagasLimpas();
			pl.Ficha.BP = 1_000;
			GravarAPlantada("Humano do Disco", 2 * vegeta.GatilhoBp, raca: "Human");
			List<string> doHumano = Resetar(vegeta.Id);
			bool humanoNaoTraz = DormindoDoZero(_sagas.Do(vegeta.Id));
			GravarAPlantada("Saiyajin do Disco", 2 * vegeta.GatilhoBp, raca: "Saiyan");
			List<string> doSaiyajin = Resetar(vegeta.Id);
			string registroDoSaiyajin = _sagas.Do(vegeta.Id)?.MarcoBatidoPor ?? "";
			AfirmarCh($"**...E A RACA DO MARCO VALE NO DISCO** (o pedido 352, a regra da auditoria do boot): a saga \"{vegeta.Nome}\" so vem por um "
					  + $"{vegeta.GatilhoRaca} -- o humano gravado com o dobro do marco a deixa dormindo; o {vegeta.GatilhoRaca} gravado vira o registro",
					  humanoNaoTraz && registroDoSaiyajin == "Saiyajin do Disco",
					  $"o humano a deixou dormindo {humanoNaoTraz}; registro com o Saiyajin '{registroDoSaiyajin}'; "
					  + string.Join(" | ", doHumano) + " || " + string.Join(" | ", doSaiyajin));
			foreach (ServerPlayer ch in ChefesNoMundo()) RemoverNpc(ch);
			TirarANaveDoElo(vegeta);

			// ---- R3f. A CONTA BANIDA NAO CONTA: o admin bane quem abusou do bug -- a copia gravada dele, acima do marco do Cell, nao traz a saga
			SagasLimpas();
			ACadeiaAte(cell, aindaContando: false);
			pl.Ficha.BP = 1_000;
			GravarAPlantada("Banido do Disco", 2 * cell.GatilhoBp, banida: true);
			List<string> doBanido = Resetar(cell.Id);
			AfirmarCh("**...E A CONTA BANIDA NAO CONTA** (o pedido 352): o admin bane quem abusou do bug e reseta a saga do Cell -- a copia gravada dele, "
					  + "acima do marco, fica de fora: a saga dorme, com os androides fora do mundo, e o admin le \"ninguem bateu o marco\"",
					  DormindoDoZero(_sagas.Do(cell.Id)) && !MoldesNoMundo("androide_17", "androide_18")
					  && Leu(doBanido, "Agora: adormecida (ninguém bateu o marco)"),
					  $"agora {_sagas.Do(cell.Id)?.Fase}, registro '{_sagas.Do(cell.Id)?.MarcoBatidoPor}'; " + string.Join(" | ", doBanido));
			foreach (ServerPlayer ch in ChefesNoMundo()) RemoverNpc(ch);
			GravarAPlantada(null, 0);

			// ---- R4. o id que nao existe
			List<string> errou = Ouvir(() => VerboDeAdmin(pl, "admin_saga_resetar", "nao_existe"));
			AfirmarCh("...e um id que nao existe e recusado com a lista das sagas", errou.Any(f => f.Contains(elo.Id, StringComparison.Ordinal)),
					  string.Join(" | ", errou));
		}
		finally
		{
			ResetSoRecomecaDeTeste = ResetSemODiscoDeTeste = DiscoContaQuemEstaNoJogoDeTeste = false;
			DiscoComAsBancadasDeTeste = false;
			EscutaDasSagas = null;
			EscutaDeEscolhas = null;
			foreach (ServerPlayer ch in ChefesNoMundo()) RemoverNpc(ch);
			foreach (EloDaSaga e in _cadeia) TirarANaveDoElo(e);
			_observadoresDaSaga.Clear();
			_esperaNaFila.Clear();
			_cenasDePodNaFila.Clear();
			GravarAPlantada(null, 0);
			if (contaDoHeroi != null && _store != null)
			{
				contaDoHeroi.Slots[vagaDoAlt] = altDeAntes;
				_store.Gravar(contaDoHeroi);
			}
			pl.Ficha.BP = bpDeVolta;
			if (!pl.Zone.Equals(zonaDeVolta)) MoveToZone(pl.Id, zonaDeVolta, posDeVolta);
			SagasLimpas();
		}
	}


	// =====================================================================
	// V) PULAR UMA SAGA JA COM O CHEFE MORTO (dono, 2026-10-20)
	// =====================================================================
	private void PularUmaSaga(ServerPlayer pl)
	{
		GD.Print("[chefes] -- V) pular uma saga ja com o chefe morto, pelo verb de admin (dono, 2026-10-20) --");
		const string Pedido = "(*\"adicione um botao q pula uma saga ja matando o boss, pq sem querer resetei todas as sagas do server\"*)";

		// O FREEZA DE NAMEK NO MUNDO, pelo nascimento de producao da saga, com a Death Ball do ultimato no ar
		(EstadoDoElo Est, EstadoDoChefe Ec, ServerPlayer? Corpo) FreezaNoMundo()
		{
			SagasLimpas();
			(_, EstadoDoElo est, EstadoDoChefe ec) = SagaComOChefeNoMundo("freeza_namek", "freeza_namek");
			ServerPlayer? corpo = _players.GetValueOrDefault(ec.Corpo);
			if (corpo != null) ComecarASupernova(corpo, Jandirus.Core.Npc.AtaqueDoUltimato.DeathBall);
			return (est, ec, corpo);
		}

		// O CELL MORTO NA FORMA PERFEITA E VOLTANDO EM UM MINUTO (o Super Perfeito armado: `MorreuOChefe`) -- onde o "pular" mais importa
		(EstadoDoElo Est, EstadoDoChefe Ec) CellVoltando()
		{
			SagasLimpas();
			(_, EstadoDoElo est, EstadoDoChefe ec) = SagaComOChefeNoMundo("cell", "cell");
			if (_players.TryGetValue(ec.Corpo, out ServerPlayer? c)) RemoverNpc(c);
			ec.Fase = FaseDoChefe.Derrotado;
			ec.Corpo = 0;
			ec.Degrau = 3;
			ec.RessurgeEm = _relogioDoMundo + 60;
			est.Fase = FaseDaSaga.EmCurso;
			return (est, ec);
		}

		// UM MINUTO DE MUNDO DEPOIS: o Cell voltou? E ele e candidato a vilao do Inferno (derrotado e sem volta armada)?
		(bool Voltou, bool NoInferno) UmMinutoDepois()
		{
			_relogioDoMundo += 61;
			TickDasSagas();
			return (ChefesNoMundo().Any(c => c.Papel?.Molde.Id == "cell"),
					ViloesDoInferno.Candidatos(_cadeia, _sagas).Any(x => x.Ficha.Molde == "cell"));
		}

		// ---- O FREEZA: a saga fecha VENCIDA, ele sai do mundo (a Death Ball desfeita) e o admin ouve o que mudou
		(EstadoDoElo estF, EstadoDoChefe ecF, ServerPlayer? freeza) = FreezaNoMundo();
		bool estavaNoMundo = freeza != null && ecF.Fase == FaseDoChefe.NoMundo && freeza.SupernovaDesde != 0;
		List<string> pulou = Ouvir(() => VerboDeAdmin(pl, "admin_saga_pular", "freeza_namek"));
		bool saiu = freeza == null || !_players.ContainsKey(freeza.Id);
		AfirmarCh($"**O ADMIN PULA A SAGA JA COM O CHEFE MORTO** {Pedido}: a do Freeza de Namek, com ele no mundo e a Death Ball no ar, fecha VENCIDA "
				  + "-- ele derrotado e fora do mundo, a esfera desfeita, e o admin ouve o que mudou",
				  estavaNoMundo && estF.Fase == FaseDaSaga.Vencida && ecF.Fase == FaseDoChefe.Derrotado && ecF.Corpo == 0 && saiu
				  && freeza is { SupernovaDesde: 0 } && pulou.Any(f => f.Contains("pulada", StringComparison.Ordinal)),
				  $"no mundo com a esfera {estavaNoMundo}; saga {estF.Fase}; chefe {ecF.Fase}; saiu {saiu}; esfera {freeza?.SupernovaDesde}; "
				  + string.Join(" | ", pulou));

		// ---- O CELL VOLTANDO: pulada, a saga nao o traz Super Perfeito -- e o derrotado vira vilao do Inferno, como na vitoria
		(EstadoDoElo estC, EstadoDoChefe ecC) = CellVoltando();
		Ouvir(() => VerboDeAdmin(pl, "admin_saga_pular", "cell"));
		(bool voltou, bool noInferno) = UmMinutoDepois();
		AfirmarCh("**...E QUEM IA VOLTAR NAO VOLTA**: o Cell morto na forma perfeita, voltando Super Perfeito em um minuto -- pulada a saga, um minuto "
				  + "depois ele nao esta no mundo, e e candidato a vilao do Inferno (o que a vitoria faz)",
				  estC.Fase == FaseDaSaga.Vencida && ecC.RessurgeEm == 0 && !voltou && noInferno,
				  $"saga {estC.Fase}; volta em {ecC.RessurgeEm:0}; voltou {voltou}; no Inferno {noInferno}");

		// ---- A SAGA ADORMECIDA (o marco nunca batido): a do Boo fecha vencida, com ele derrotado -- e o Bills acorda pelo estado
		SagasLimpas();
		Ouvir(() => VerboDeAdmin(pl, "admin_saga_pular", BillsEWhis.SagaQueOAcorda));
		EstadoDoElo? boo = _sagas.Do(BillsEWhis.SagaQueOAcorda);
		AfirmarCh("**...E A SAGA QUE NEM COMECOU TAMBEM**: a do Boo, adormecida, fecha vencida com ele derrotado -- o vilao do Inferno e a historia "
				  + "do Bills (que pergunta pelo Boo vencido) vem do estado",
				  boo is { Fase: FaseDaSaga.Vencida } && boo.Chefes.Any(c => c.Molde == "majin_boo" && c.Fase == FaseDoChefe.Derrotado)
				  && ViloesDoInferno.Candidatos(_cadeia, _sagas).Any(x => x.Ficha.Molde == "majin_boo"),
				  $"saga {boo?.Fase}; chefes {string.Join(", ", boo?.Chefes.Select(c => $"{c.Molde} {c.Fase}") ?? [])}");

		List<string> errou = Ouvir(() => VerboDeAdmin(pl, "admin_saga_pular", "nao_existe"));
		AfirmarCh("...e um id que nao existe e recusado com a lista das sagas", errou.Any(f => f.Contains("freeza_namek", StringComparison.Ordinal)),
				  string.Join(" | ", errou));

		// ---- CONTRA-EXEMPLO: o pular que so troca a fase -- o Freeza fica no mundo, e o Cell segue armado pra voltar (fora do Inferno)
		PularSoAFaseDeTeste = true;
		bool freezaFicou, cellForaDoInferno;
		try
		{
			(_, _, ServerPlayer? f2) = FreezaNoMundo();
			Ouvir(() => VerboDeAdmin(pl, "admin_saga_pular", "freeza_namek"));
			freezaFicou = f2 != null && _players.ContainsKey(f2.Id);
			CellVoltando();
			Ouvir(() => VerboDeAdmin(pl, "admin_saga_pular", "cell"));
			cellForaDoInferno = !UmMinutoDepois().NoInferno;
		}
		finally { PularSoAFaseDeTeste = false; }
		AfirmarCh("   CONTRA-EXEMPLO (o pular que so troca a fase): o Freeza ficaria no mundo e o Cell, armado pra voltar, fora do Inferno -- as reguas de "
				  + "cima reprovariam", freezaFicou && cellForaDoInferno, $"o Freeza ficou {freezaFicou}; o Cell fora do Inferno {cellForaDoInferno}");
		SagasLimpas();
	}

	private long _tiqueDaLutaDeChefe;

	/// <summary>Um tique de producao, na ordem do `_Process` -- o que uma luta de chefe atravessa.</summary>
	private void TiqueDaLutaDeChefe(int i)
	{
		double dt = Protocol.TickSeconds;
		MontarAsGrades();
		TickCombate(dt);
		TickDosRelogiosDoCorpo(dt);
		TickDosCorposSemDono(dt);
		TickDosCanaisDeKi(dt);
		TickDosProjeteis(dt);
		TickDosEmbatesDeKi(dt);
		TickDoPrazoDeRaioDaIa(dt);
		TickDoSegundoApertoDaIa();
		if (i % 30 == 0) TickDoRoteiro();
		_tiqueDaLutaDeChefe++;
	}

	// =====================================================================
	// AS SAGAS DA BANCADA
	// =====================================================================
	/// <summary>Um estado de sagas limpo, todos os elos dormindo, no dia de hoje -- o comeco de cada familia das sagas.</summary>
	private void SagasLimpas()
	{
		foreach (ServerPlayer c in ChefesNoMundo()) RemoverNpc(c);
		_sagas = new EstadoDasSagas { Elos = [.. _cadeia.Select(e => new EstadoDoElo { Id = e.Id })], UltimoDiaVisto = DiaDoMundo };
		_sagasPorRetomar = false;
		_vilaoPorRetomar = null;
	}

	/// <summary>A saga ja disparada, com o chefe pinado na media de agora e chegando HOJE (pelo nascimento de producao).</summary>
	private (EloDaSaga Elo, EstadoDoElo Est, EstadoDoChefe Ec) SagaComOChefeNoMundo(string id, string molde)
	{
		EloDaSaga elo = Array.Find(_cadeia, e => e.Id == id)!;
		EstadoDoElo est = _sagas.Do(id)!;
		est.Disparou = true;
		est.Fase = FaseDaSaga.Contando;
		var ec = new EstadoDoChefe { Molde = molde, DiasRestantes = 0, Bps = Sagas.Pinar(_moldes!.Get(molde)!, MediaDoServidor()) };
		est.Chefes.Add(ec);
		NascerChefeDaSaga(elo, est, ec);
		return (elo, est, ec);
	}

	/// <summary>O `sagas.json` como ESTA NO DISCO -- e nao a memoria: um estado que so vive em memoria some no reinicio.</summary>
	private EstadoDasSagas? SagasDoDisco()
	{
		try
		{
			return JsonSerializer.Deserialize<EstadoDasSagas>(System.IO.File.ReadAllText(CaminhoDasSagas),
				new JsonSerializerOptions { IncludeFields = true });
		}
		catch { return null; }
	}

	/// <summary>
	/// O REINICIO DA BANCADA: os corpos que nao atravessam o processo somem (chefes e o vilao), a memoria das sagas e jogada fora, o relogio
	/// do mundo recomeca do zero, o estado volta do DISCO (`CarregarSagas`) e o primeiro tique da cadeia roda (o `RetomarSagas`).
	/// </summary>
	private void ReiniciarAsSagas()
	{
		foreach (ServerPlayer c in ChefesNoMundo()) RemoverNpc(c);
		if (_vilaoDoInferno is { } v && _players.TryGetValue(v.Npc, out ServerPlayer? corpo)) RemoverNpc(corpo);
		_vilaoDoInferno = null;
		_vilaoPorRetomar = null;
		_relogioDoMundo = 0;
		_sagas = new EstadoDasSagas();
		CarregarSagas();
		TickDasSagas();
	}

	// =====================================================================
	// F) A FORMA NO DISCO
	// =====================================================================
	private void AFormaNoDisco()
	{
		GD.Print("[chefes] -- F) a forma no disco: o Freeza que se transforma volta do reinicio na forma em que estava --");

		// a forma 3 por dano, pelo caminho de producao (o roteiro le o pior membro); o monitor da cadeia (1 Hz) copia o degrau -- e mais nada
		int Transformar(ServerPlayer f)
		{
			for (int passo = 0; passo < 2; passo++)
			{
				PorPiorMembroEm(f, f.Papel!.GatilhoAtual - 0.01);
				TickDoRoteiro();
			}
			MonitorarElos();
			return f.Papel!.Estagio;
		}

		SagasLimpas();
		_sagas.Do("freeza_vegeta")!.Fase = FaseDaSaga.Vencida;
		(EloDaSaga elo, EstadoDoElo est, EstadoDoChefe ec) = SagaComOChefeNoMundo("freeza_namek", "freeza_namek");
		SalvarSagas();   // o disco com o Freeza na forma 1
		ServerPlayer? freeza = _players.GetValueOrDefault(ec.Corpo);
		AfirmarCh("(montagem) o Freeza de Namek chegou pelo nascimento de saga, na forma 1", freeza?.Papel?.Estagio == 0);
		if (freeza == null) return;
		int forma = Transformar(freeza);
		int noDisco = SagasDoDisco()?.Do("freeza_namek")?.Chefes.FirstOrDefault()?.Degrau ?? -1;
		AfirmarCh("**A FORMA VAI PRO DISCO NA HORA**: o Freeza se transforma por dano (forma 3) e o `sagas.json` ja diz forma 3 -- sem virada de "
				  + "dia, sem morte, sem gravacao a mao", forma == 2 && noDisco == 2, $"forma {forma + 1}; no disco {noDisco + 1}");

		ReiniciarAsSagas();
		ServerPlayer? voltou = ChefesNoMundo().FirstOrDefault(c => c.Papel?.Molde.Id == "freeza_namek");
		string corpoDaForma3 = _moldes!.Get("freeza_namek")!.Estagios[2].Corpo;
		AfirmarCh("**O FREEZA VOLTA DO REINICIO NA FORMA EM QUE ESTAVA** (*\"ele deveria voltar na forma q ele estava\"*): o processo cai, o estado "
				  + "volta do disco e o primeiro tique o poe de volta no mundo -- na forma 3, com o corpo dela",
				  voltou?.Papel?.Estagio == 2 && corpoDaForma3.Length > 0 && voltou.Visual.FormasDeFrost.FirstOrDefault() == corpoDaForma3,
				  $"forma {(voltou?.Papel?.Estagio ?? -1) + 1}; corpo {voltou?.Visual.FormasDeFrost.FirstOrDefault()} (o da forma 3: {corpoDaForma3})");

		// O "SAVE ALL" (o verb do admin, o `salvar` do terminal) grava as sagas -- e o FECHAMENTO tambem
		if (voltou != null && _sagas.Do("freeza_namek") is { Chefes.Count: > 0 } est2)
		{
			est2.Chefes[0].DiasRestantes = 4242;   // um numero que so a memoria tem
			GravarTudoAgora();
			AfirmarCh("...e o \"Save All\" grava as sagas junto (o personagem, o mundo, as bases, os cargos -- e agora elas)",
					  SagasDoDisco()?.Do("freeza_namek")?.Chefes.FirstOrDefault()?.DiasRestantes == 4242);
			est2.Chefes[0].DiasRestantes = 0;
		}
		string fechamento = CorpoDoMetodo(LerFonteDaBancada("Server/GameServer.cs"), "public void SalvarEParar(");
		AfirmarCh("...e o FECHAMENTO do servidor tambem (`SalvarEParar` chama o `SalvarSagas`) -- antes ele gravava tudo menos elas",
				  fechamento.Length > 100 && fechamento.Contains("SalvarSagas();"), $"{fechamento.Length} caracteres lidos");

		// o contra-exemplo: a forma nova so vai pro disco no proximo evento
		SagasLimpas();
		_sagas.Do("freeza_vegeta")!.Fase = FaseDaSaga.Vencida;
		(_, _, EstadoDoChefe ec3) = SagaComOChefeNoMundo("freeza_namek", "freeza_namek");
		SalvarSagas();
		DegrauSoNoProximoEventoDeTeste = true;
		int formaComODefeito, voltouComODefeito;
		try
		{
			formaComODefeito = _players.TryGetValue(ec3.Corpo, out ServerPlayer? f3) ? Transformar(f3) : -1;
			ReiniciarAsSagas();
			voltouComODefeito = ChefesNoMundo().FirstOrDefault(c => c.Papel?.Molde.Id == "freeza_namek")?.Papel?.Estagio ?? -1;
		}
		finally { DegrauSoNoProximoEventoDeTeste = false; }
		AfirmarCh("(defeito injetado: a forma so vai pro disco no proximo evento, o jogo de antes) o Freeza que se transformou volta do reinicio "
				  + "na FORMA 1 -- a regua de cima REPROVA", formaComODefeito == 2 && voltouComODefeito == 0,
				  $"forma antes do reinicio {formaComODefeito + 1}; depois {voltouComODefeito + 1}");
		SagasLimpas();
	}

	// =====================================================================
	// C) O CELL QUE VOLTA DO ALEM
	// =====================================================================
	private void OCellQueVoltaDoAlem()
	{
		GD.Print("[chefes] -- C) o Cell que volta do alem: o tempo que faltava atravessa o reinicio --");
		ChefeDaSaga fichaDoCell = Array.Find(Array.Find(_cadeia, e => e.Id == "cell")!.Chefes, c => c.Molde == "cell")!;

		double FaltavaDepoisDoReinicio()
		{
			SagasLimpas();
			foreach (string id in new[] { "freeza_vegeta", "freeza_namek" }) _sagas.Do(id)!.Fase = FaseDaSaga.Vencida;
			EstadoDoElo est = _sagas.Do("cell")!;
			est.Disparou = true;
			est.Fase = FaseDaSaga.EmCurso;
			// UMA HORA DE JOGO no relogio do mundo, e o Cell morto na forma perfeita voltando em 40 s
			_relogioDoMundo = 3600;
			est.Chefes.Add(new EstadoDoChefe
			{
				Molde = "cell", Fase = FaseDoChefe.Derrotado, Degrau = 3, RessurgeEm = _relogioDoMundo + 40,
				Bps = Sagas.Pinar(_moldes!.Get("cell")!, MediaDoServidor()),
			});
			SalvarSagas();
			ReiniciarAsSagas();   // o relogio do mundo recomeca do zero
			EstadoDoChefe? ec = _sagas.Do("cell")?.Chefes.FirstOrDefault();
			return ec == null ? -1 : ec.RessurgeEm - _relogioDoMundo;
		}

		double falta = FaltavaDepoisDoReinicio();
		AfirmarCh("**O CELL QUE VOLTAVA EM 40 S VOLTA EM 40 S DEPOIS DO REINICIO**: o tempo que faltava vai pro disco, e o relogio do mundo, que "
				  + $"recomeca do zero, e re-ancorado (o prazo inteiro do DM e {fichaDoCell.RessurgeEmSegundos:0} s)",
				  falta is > 38 and < 42, $"falta {falta:0.#} s");

		RessurgeNoRelogioVelhoDeTeste = true;
		double comODefeito;
		try { comODefeito = FaltavaDepoisDoReinicio(); }
		finally { RessurgeNoRelogioVelhoDeTeste = false; }
		AfirmarCh("(defeito injetado: o `RessurgeEm` do relogio velho, o jogo de antes) o Cell so voltaria uma hora depois do boot -- a regua de "
				  + "cima REPROVA", comODefeito > 3000, $"falta {comODefeito:0} s");
		SagasLimpas();
	}

	// =====================================================================
	// I) O VILAO DO INFERNO
	// =====================================================================
	private void OVilaoDoInfernoVolta()
	{
		GD.Print("[chefes] -- I) o vilao do Inferno: volta do reinicio igual, com o tempo que lhe faltava --");

		(string Molde, int Forma, double Bp, double Zeni, long Falta)? Retrato()
		{
			if (_vilaoDoInferno is not { } v || !_players.TryGetValue(v.Npc, out ServerPlayer? npc) || npc.Papel == null) return null;
			return (v.Molde, npc.Papel.Estagio, npc.Ficha.BP, npc.Ficha.Zeni, v.Ate - NowMs());
		}

		(string Molde, int Forma, double Bp, double Zeni, long Falta)? antes, depois, comODefeito;
		SagasLimpas();
		NascerVilaoDoInferno(NowMs(), qualquerDaCadeia: true);
		antes = Retrato();
		SalvarSagas();
		ReiniciarAsSagas();
		depois = Retrato();
		AfirmarCh("**O VILAO DO INFERNO VOLTA DO REINICIO** (*\"isso pra todos os chefes n so o freeza\"*): o mesmo molde, a mesma forma, o mesmo "
				  + "BP e o mesmo premio, com o tempo que lhe faltava (e nao os 15 min de novo)",
				  antes != null && depois != null && depois.Value.Molde == antes.Value.Molde && depois.Value.Forma == antes.Value.Forma
				  && Math.Abs(depois.Value.Bp - antes.Value.Bp) < 1 && Math.Abs(depois.Value.Zeni - antes.Value.Zeni) < 1e-6
				  && depois.Value.Falta > 0 && depois.Value.Falta <= antes.Value.Falta,
				  $"antes {antes}; depois {depois}");

		VilaoSoNaMemoriaDeTeste = true;
		try
		{
			SagasLimpas();
			NascerVilaoDoInferno(NowMs(), qualquerDaCadeia: true);
			SalvarSagas();
			ReiniciarAsSagas();
			comODefeito = Retrato();
		}
		finally { VilaoSoNaMemoriaDeTeste = false; }
		AfirmarCh("(defeito injetado: o vilao so na memoria, o jogo de antes) depois do reinicio o Inferno esta vazio -- a regua de cima REPROVA",
				  comODefeito == null, $"{comODefeito}");
		if (_vilaoDoInferno is { } v2 && _players.TryGetValue(v2.Npc, out ServerPlayer? resto)) RemoverNpc(resto);
		_vilaoDoInferno = null;
		SagasLimpas();
	}

	// =====================================================================
	// M) O MARCO BATIDO
	// =====================================================================
	private void OMarcoBatido(ServerPlayer pl)
	{
		GD.Print("[chefes] -- M) o marco batido: a saga comeca na vez dela, com quem bateu o marco fora do jogo; e a auditoria do boot --");
		EloDaSaga namek = Array.Find(_cadeia, e => e.Id == "freeza_namek")!;
		EloDaSaga vegeta = Array.Find(_cadeia, e => e.Id == "freeza_vegeta")!;
		double bpDeVolta = pl.Ficha.BP;

		// 1. a cadeia esperando: a saga 1 em curso (o Freeza ainda a caminho), e o jogador passa do marco da 2
		(bool Registrou, bool EsperouAVez, bool Disparou) NaVezDela()
		{
			SagasLimpas();
			EstadoDoElo e1 = _sagas.Do("freeza_vegeta")!;
			e1.Disparou = true;
			e1.Fase = FaseDaSaga.Contando;
			e1.Chefes.Add(new EstadoDoChefe { Molde = "freeza_vegeta", DiasRestantes = 99, Bps = [1] });
			pl.Ficha.BP = namek.GatilhoBp * 2;
			ConferirMarcos();
			EstadoDoElo e2 = _sagas.Do("freeza_namek")!;
			bool registrou = e2.MarcoBatidoPor == pl.Name;
			bool esperou = !e2.Disparou;
			// quem bateu o marco SAI (nenhum online passa dele agora), e a saga 1 acaba
			pl.Ficha.BP = 1;
			e1.Fase = FaseDaSaga.Vencida;
			e1.Chefes.Clear();
			// (2026-11-01, o pedido 210) ...e a SAGA SAIYAJIN, que fica entre a 1 e Namek (a ordem do anime), e PULADA -- vencida, como o botao do
			// admin: ela e medida na `--saiyajinteste`, e o que esta regua mede e o registro de Namek esperando a vez dele
			foreach (string daSagaSaiyajin in new[] { "raditz", "saiyajins" })
				if (_sagas.Do(daSagaSaiyajin) is { } pulado) { pulado.Disparou = true; pulado.Fase = FaseDaSaga.Vencida; pulado.Chefes.Clear(); }
			ConferirMarcos();
			return (registrou, esperou, e2 is { Disparou: true, Fase: FaseDaSaga.Contando });
		}

		var naVez = NaVezDela();
		AfirmarCh("**O MARCO BATIDO FICA REGISTRADO, E A SAGA COMECA NA VEZ DELA** (*\"caso ... tenham cumprido o requisito dela ela inicie\"*): "
				  + "com a cadeia esperando, quem passa do marco da saga 2 fica no registro; a saga 1 acaba com ele fora -- e a 2 comeca do mesmo jeito",
				  naVez.Registrou && naVez.EsperouAVez && naVez.Disparou, $"{naVez}");
		MarcoSoDeQuemEstaAquiDeTeste = true;
		(bool Registrou, bool EsperouAVez, bool Disparou) soOnline;
		try { soOnline = NaVezDela(); }
		finally { MarcoSoDeQuemEstaAquiDeTeste = false; }
		AfirmarCh("(defeito injetado: so dispara com quem esta online, o jogo de antes) a saga 2 fica esperando alguem do marco aparecer -- a regua "
				  + "de cima REPROVA", soOnline.Registrou && !soOnline.Disparou, $"{soOnline}");

		// 2. a auditoria do boot: a saga 1 dormindo, ninguem online no marco -- e no DISCO um Saiyajin que ja passou dele
		if (_store != null)
		{
			var plantada = new AccountSave { Conta = ContaPlantadaDosChefes };
			plantada.Slots[0] = new CharacterSave { Nome = "Kakaroto do Disco", Raca = "Saiyan", Ficha = new Fighter { Race = "Saiyan", BP = vegeta.GatilhoBp * 3 } };
			_store.Gravar(plantada);
		}
		(string Marco, bool Disparou) Boot()
		{
			SagasLimpas();
			pl.Ficha.BP = 1;
			DiscoComAsBancadasDeTeste = true;
			try { AuditarSagasNoBoot(); }
			finally { DiscoComAsBancadasDeTeste = false; }
			ConferirMarcos();
			EstadoDoElo e1 = _sagas.Do("freeza_vegeta")!;
			return (e1.MarcoBatidoPor, e1 is { Disparou: true, Fase: FaseDaSaga.Contando });
		}

		var boot = Boot();
		AfirmarCh("**A AUDITORIA DO BOOT ACHA O MARCO NO DISCO** (*\"faça o server checar ... ou tenham cumprido o requisito dela\"*): o jogo de "
				  + "antes so conferia os online; no boot, um Saiyajin gravado acima do marco do Planeta Vegeta e registrado -- e a saga 1 comeca",
				  boot.Marco == "Kakaroto do Disco" && boot.Disparou, $"{boot}");
		SemAuditoriaDeTeste = true;
		(string Marco, bool Disparou) semAuditoria;
		try { semAuditoria = Boot(); }
		finally { SemAuditoriaDeTeste = false; }
		AfirmarCh("(defeito injetado: sem a auditoria, o jogo de antes) a saga 1 continua dormindo -- a regua de cima REPROVA",
				  semAuditoria.Marco.Length == 0 && !semAuditoria.Disparou, $"{semAuditoria}");

		// 3. o "disparada sem comecar" (o save cortado no meio): volta a esperar o marco, do comeco
		SagasLimpas();
		EstadoDoElo cortada = _sagas.Do("freeza_vegeta")!;
		cortada.Disparou = true;
		cortada.Chefes.Add(new EstadoDoChefe { Molde = "freeza_vegeta" });
		AuditarSagasNoBoot();
		AfirmarCh("...e a saga MARCADA E NUNCA COMECADA (o `Disparou` sem fase de um save cortado) volta a esperar o marco, do comeco",
				  cortada is { Disparou: false, Fase: FaseDaSaga.Adormecida, Chefes.Count: 0 }, $"{cortada.Disparou} {cortada.Fase} {cortada.Chefes.Count}");

		pl.Ficha.BP = bpDeVolta;
		SagasLimpas();
	}

	// =====================================================================
	// M2) O MARCO DO CELL EM 20M (2026-10-26)
	// =====================================================================
	/// <summary>
	/// O dono: *"Faça com q a saga cell/androides comece quando o bp seja 20m e nao 5m"*. O marco e DADO (`gatilhoBp` no `npcs.json`), entao a
	/// prova e pelo funil que o tique de producao usa (<see cref="QuemBateOMarco"/>): 19,9M nao bate, 20M bate. E a metade que nao se ve no
	/// dado: um save de antes pode ter ANOTADO quem bateu os 5M (o registro do marco, que dispara a saga na vez dela) -- a auditoria do boot
	/// tem que o apagar, e manter o registro de quem bateu os 20M de verdade.
	/// </summary>
	private void OMarcoDoCellEm20M(ServerPlayer pl)
	{
		GD.Print("[chefes] -- M2) o marco do Cell: a saga dos Androides e do Cell comeca aos 20M de BP base, e nao mais aos 5M --");
		EloDaSaga? cell = Array.Find(_cadeia, e => e.Id == "cell");
		if (cell == null) { AfirmarCh("(montagem) a cadeia tem a saga do Cell", false); return; }
		double bpDeVolta = pl.Ficha.BP;

		// 1. o funil do marco, com o heroi da bancada sozinho no mundo
		bool Bate(double bp)
		{
			pl.Ficha.BP = bp;
			return QuemBateOMarco(cell) == pl;
		}
		bool com5 = Bate(5_000_000), com19 = Bate(19_900_000), com20 = Bate(20_000_000);
		AfirmarCh("**A SAGA DO CELL COMECA AOS 20M** (*\"Faça com q a saga cell/androides comece quando o bp seja 20m e nao 5m\"*): o marco "
				  + "dela e 20M de BP base -- com 5M e com 19,9M o heroi nao bate o marco, com 20M bate",
				  cell.GatilhoBp == 20_000_000 && !com5 && !com19 && com20,
				  $"marco {cell.GatilhoBp:N0}; 5M {com5}, 19,9M {com19}, 20M {com20}");

		// 2. o registro de antes: a cadeia esperando (a saga do Freeza de Namek em curso), e o save anotou alguem nos 5M
		const string Velho = "Velho do Marco de 5M", Novo = "Novo do Marco de 20M";
		(string DoVelho, string DoNovo) Boot()
		{
			string depois(string quem, double bpDele)
			{
				SagasLimpas();
				pl.Ficha.BP = 1;
				EstadoDoElo est = _sagas.Do("cell")!;
				est.MarcoBatidoPor = quem;
				est.MarcoBatidoComBp = bpDele;
				est.MarcoPeloGanho = true;   // (2026-12-08, o pedido 325) os dois sao registros do BP ganho: aqui se mede o marco que subiu
				AuditarSagasNoBoot();
				return est.MarcoBatidoPor;
			}
			return (depois(Velho, 5_000_000), depois(Novo, 25_000_000));
		}
		var boot = Boot();
		AfirmarCh("**...E O REGISTRO DOS 5M NAO DISPARA A SAGA**: no boot, o registro de quem bateu o marco VELHO (5M) e apagado; o de quem bateu "
				  + "os 20M fica",
				  boot.DoVelho != Velho && boot.DoNovo == Novo, $"{boot}");
		RegistroVelhoValeDeTeste = true;
		(string DoVelho, string DoNovo) comODefeito;
		try { comODefeito = Boot(); }
		finally { RegistroVelhoValeDeTeste = false; }
		AfirmarCh("(defeito injetado: o registro velho vale, o jogo de antes) o registro dos 5M sobrevive ao boot -- a regua de cima REPROVA",
				  comODefeito.DoVelho == Velho, $"{comODefeito}");

		pl.Ficha.BP = bpDeVolta;
		SagasLimpas();
	}

	// =====================================================================
	// M3) O MARCO PELO BP GANHO (2026-12-08, o pedido 325)
	// =====================================================================
	/// <summary>
	/// O dono: *"faca o bp q da o gatilho das sagas n ser baseado no bp inicial dos personagens e sim baseado no bp ganho por eles ... pq se
	/// nao se alguem spawna de lssj, o server automaticamente ja comeca a saga do freeza em vegeta"*. O marco conta o BP base MENOS o
	/// nascimento (`Fighter.bpDeNascimento`, gravado pelo `MarcarONascimento` na porta do personagem novo); o personagem de antes do pedido
	/// desconta o TETO do nascimento da raca e da classe dele. As outras familias poem o nascimento do heroi em 0 (a montagem, como antes do
	/// pedido); esta poe nascimentos de verdade e devolve o 0 no fim.
	/// </summary>
	private void OMarcoPeloBpGanho(ServerPlayer pl, int porta)
	{
		GD.Print("[chefes] -- M3) o marco pelo BP ganho: o que o personagem ganhou depois de nascer, com o eco da reencarnacao no nascimento --");
		EloDaSaga raditz = Array.Find(_cadeia, e => e.Id == "raditz")!;
		EloDaSaga cell = Array.Find(_cadeia, e => e.Id == "cell")!;
		double bpDeVolta = pl.Ficha.BP, nascimentoDeVolta = pl.Ficha.bpDeNascimento;

		// 1. o funil do marco: quem NASCEU acima dele nao o bate pelo parto; quem GANHOU o marco depois de nascer, bate
		bool Bate(double nascimento, double bp)
		{
			pl.Ficha.bpDeNascimento = nascimento;
			pl.Ficha.BP = bp;
			return QuemBateOMarco(cell) == pl;
		}
		bool nasceuAcima = Bate(30_000_000, 30_000_000), ganhouQuase = Bate(30_000_000, 49_900_000), ganhouOMarco = Bate(30_000_000, 50_000_000);
		AfirmarCh("**O MARCO E O BP GANHO, E NAO O DE NASCIMENTO** (*\"n ser baseado no bp inicial dos personagens e sim baseado no bp ganho "
				  + "por eles\"*): o heroi nascido com 30M nao bate o marco de 20M do Cell pelo parto, nem com 19,9M ganhos -- com 20M ganhos, bate",
				  !nasceuAcima && !ganhouQuase && ganhouOMarco, $"nasceu acima {nasceuAcima}; 19,9M ganhos {ganhouQuase}; 20M ganhos {ganhouOMarco}");

		// 2. o registro, com a cadeia esperando (o Freeza no Vegeta em curso): quem ganhou o marco do Cell fica anotado com o que GANHOU
		SagasLimpas();
		EstadoDoElo emCurso = _sagas.Do("freeza_vegeta")!;
		emCurso.Disparou = true;
		emCurso.Fase = FaseDaSaga.Contando;
		emCurso.Chefes.Add(new EstadoDoChefe { Molde = "freeza_vegeta", DiasRestantes = 99, Bps = [1] });
		pl.Ficha.bpDeNascimento = 5_000_000;
		pl.Ficha.BP = 5_000_000 + cell.GatilhoBp;
		ConferirMarcos();
		EstadoDoElo doCell = _sagas.Do("cell")!;
		(string Quem, double Bp, bool PeloGanho, bool Disparou) anotado = (doCell.MarcoBatidoPor, doCell.MarcoBatidoComBp, doCell.MarcoPeloGanho,
																			doCell.Disparou);
		AfirmarCh("...E O REGISTRO GUARDA O BP GANHO: com a cadeia esperando a vez do Cell, o heroi que ganhou o marco fica anotado com os 20M que "
				  + "GANHOU (e nao com os 25M que tem), marcado como registro do marco pelo BP ganho",
				  anotado.Quem == pl.Name && anotado.Bp == cell.GatilhoBp && anotado.PeloGanho && !anotado.Disparou, $"{anotado}");

		// 3. o boot: o registro pelo ganho vai ao disco e volta com a marca, e fica; o de antes do pedido (o BP inteiro, sem a marca) cai
		pl.Ficha.BP = 1;
		SalvarSagas();
		_sagas = new EstadoDasSagas();
		CarregarSagas();
		EstadoDoElo? doCellDoDisco = _sagas.Do("cell");
		bool voltouComAMarca = doCellDoDisco is { MarcoPeloGanho: true };
		AuditarSagasNoBoot();
		string ficouNoBoot = doCellDoDisco?.MarcoBatidoPor ?? "(sem o elo)";
		const string DeAntes = "Anotado Antes do Pedido";
		SagasLimpas();
		EstadoDoElo deAntes = _sagas.Do("cell")!;
		deAntes.MarcoBatidoPor = DeAntes;
		deAntes.MarcoBatidoComBp = 25_000_000;
		AuditarSagasNoBoot();
		string quemFicouDeAntes = deAntes.MarcoBatidoPor;
		AfirmarCh("**O REGISTRO DE ANTES DO PEDIDO CAI NO BOOT, E O DO BP GANHO FICA**: o registro anotado pelo ganho vai ao disco e volta com a "
				  + "marca, e o boot o guarda; o de antes do pedido (25M do BP inteiro, sem a marca, acima do marco) e apagado uma vez -- quem ganhou "
				  + "o marco e procurado de novo",
				  voltouComAMarca && ficouNoBoot == pl.Name && quemFicouDeAntes != DeAntes,
				  $"voltou com a marca {voltouComAMarca}; ficou no boot '{ficouNoBoot}'; o de antes virou '{quemFicouDeAntes}'");

		// 4. o disco: o Lendario gravado com o nascimento de 18 mil so e achado pelo marco do Freeza no Vegeta (10 mil, Saiyajin) quando GANHOU
		// 10 mil. 5. ...e o Lendario de antes do pedido (sem o nascimento gravado) desconta o teto do nascimento dele (ate ~21 mil)
		const string Lendario = "Lendario do Disco";
		string NoBoot(double nascimento, double bp)
		{
			if (_store == null) return "(sem disco)";
			var plantada = new AccountSave { Conta = ContaPlantadaDosChefes };
			plantada.Slots[0] = new CharacterSave
			{
				Nome = Lendario, Raca = "Saiyan",
				Ficha = new Fighter { Race = "Saiyan", Class = "Legendary", BP = bp, bpDeNascimento = nascimento },
			};
			_store.Gravar(plantada);
			SagasLimpas();
			pl.Ficha.BP = 1;
			DiscoComAsBancadasDeTeste = true;
			try { AuditarSagasNoBoot(); }
			finally { DiscoComAsBancadasDeTeste = false; }
			return _sagas.Do("freeza_vegeta")!.MarcoBatidoPor;
		}
		string nasceu = NoBoot(18_000, 18_000), quase = NoBoot(18_000, 27_999), ganhou = NoBoot(18_000, 28_000);
		AfirmarCh("**A AUDITORIA DO BOOT ACHA NO DISCO QUEM GANHOU O MARCO, E NAO QUEM NASCEU ACIMA DELE** (*\"freeza em vegeta vem quando algum "
				  + "saiyajin treinando ganha 10k de bp em treino\"*): o Lendario gravado com o nascimento de 18 mil nao bate o marco de 10 mil com os "
				  + "18 mil do parto, nem com 9.999 ganhos -- com 10 mil ganhos, bate",
				  nasceu != Lendario && quase != Lendario && ganhou == Lendario, $"nasceu '{nasceu}'; 9.999 ganhos '{quase}'; 10 mil ganhos '{ganhou}'");

		double tetoDoLendario = TetoDoNascimento("Saiyan", "Legendary");
		var genomaDoLendario = Jandirus.Core.Races.Genome.Pure(Jandirus.Core.Races.RaceCatalog.ProtoDoCorpo("Saiyan"));
		genomaDoLendario.Class = "Legendary";
		double maiorParto = 0;
		if (_racas != null)
		{
			var blocoDoLendario = genomaDoLendario.Build(_racas.Protos);
			var dado = new Random(325);
			for (int i = 0; i < 4000; i++) maiorParto = Math.Max(maiorParto, genomaDoLendario.StartingBp(blocoDoLendario, dado));
		}
		string velho = NoBoot(-1, tetoDoLendario + 9_000), velhoQueGanhou = NoBoot(-1, tetoDoLendario + 10_000);
		AfirmarCh("...E O PERSONAGEM DE ANTES DO PEDIDO (sem o nascimento gravado) DESCONTA O TETO DO NASCIMENTO da raca e da classe: o do Lendario "
				  + "fica entre 20 e 21 mil (a semente da classe e 10 mil) e nenhum dos 4.000 partos sorteados passa dele -- gravado com o teto + 9 mil, "
				  + "o Lendario nao bate o marco; com o teto + 10 mil, bate",
				  tetoDoLendario > 20_000 && tetoDoLendario < 21_000 && maiorParto <= tetoDoLendario && maiorParto > tetoDoLendario - 1_000
				  && velho != Lendario && velhoQueGanhou == Lendario,
				  $"teto {tetoDoLendario:N2}; maior parto {maiorParto:N2}; teto + 9 mil '{velho}'; teto + 10 mil '{velhoQueGanhou}'");

		// 6. a porta do personagem novo (o CreateChar, por um cliente cru): o nascimento e gravado DEPOIS do eco da reencarnacao -- o eco e parte
		// do nascimento, e nao treino
		const double BpDaVidaPassada = 2_000_000;
		double eco = DmMath.Round(BpDaVidaPassada * Alem.FracaoDaReencarnacao);
		if (_store != null)
		{
			string arquivoDoEco = System.IO.Path.Combine(_store.Pasta, ContaDoEcoDosChefes + ".json");
			if (System.IO.File.Exists(arquivoDoEco)) System.IO.File.Delete(arquivoDoEco);   // o de uma rodada cortada
		}
		var cliDoEco = new ClienteCruDeTeste();
		var mesaDoEco = new MesaDeClientesCrus(this, porta, cliDoEco);
		ServerPlayer? renascido = null;
		try
		{
			if (mesaDoEco.Entra(cliDoEco) && mesaDoEco.Loga(cliDoEco, ContaDoEcoDosChefes) && cliDoEco.Slots is { Count: > 0 } vagas && !vagas[0].Ocupado
				&& ContaViva(ContaDoEcoDosChefes) is { } contaDoEco)
			{
				contaDoEco.Reencarnacao = new Reencarnacao { De = "Vida Passada", BPAntigo = BpDaVidaPassada, Fracao = Alem.FracaoDaReencarnacao };
				cliDoEco.CriarPersonagem(0, FichaDeClienteCru("Renascido"));
				if (mesaDoEco.Bombeia(() => cliDoEco.NoMundo || cliDoEco.Recusa != null, 8000) && cliDoEco.NoMundo)
					renascido = mesaDoEco.CorpoDe(ContaDoEcoDosChefes);
			}
			double nascimentoDoRenascido = renascido?.Ficha.bpDeNascimento ?? -1;
			double ganhoDoRenascido = renascido == null ? -1 : BpGanhoProMarco(renascido.Ficha, renascido.Race);
			AfirmarCh("**O NASCIMENTO E GRAVADO NA PORTA DO PERSONAGEM NOVO, COM O ECO DA REENCARNACAO DENTRO**: quem nasce numa conta com o eco "
					  + $"(10% de {BpDaVidaPassada:N0} = {eco:N0}) entra com o nascimento gravado ja com o eco -- o eco nao e BP ganho: o que o "
					  + "marco conta dele fica abaixo ate do marco do Raditz (500)",
					  renascido != null && nascimentoDoRenascido >= eco && ganhoDoRenascido >= 0 && ganhoDoRenascido < raditz.GatilhoBp,
					  $"renascido {renascido != null}; BP {(renascido?.Ficha.BP ?? -1):N0}; nascimento {nascimentoDoRenascido:N0}; "
					  + $"ganho {ganhoDoRenascido:N0}");
		}
		finally
		{
			if (renascido != null) mesaDoEco.SaiDoJogo(cliDoEco, ContaDoEcoDosChefes);
			mesaDoEco.Fecha();
		}

		pl.Ficha.BP = bpDeVolta;
		pl.Ficha.bpDeNascimento = nascimentoDeVolta;
		SagasLimpas();
	}

	// =====================================================================
	// Q) O CHEFE DA CADEIA COM FORMA POR VIR NAO SE ABSORVE (2026-11-13, o pedido 232k)
	// =====================================================================
	/// <summary>
	/// O dono, perguntado se a recusa da absorcao do Boo devia valer pro Freeza de Namek e pro Cell antes da ultima forma: *"Sim, estender"*. A
	/// absorcao do Majin e a execucao do bio-androide matam pulando o seguro do chefe (`Morrer(ignorarSeguro: true)`): o Freeza nocauteado na
	/// forma 1 e absorvido morria, e a saga fechava sem as outras quatro. Pelas portas de producao -- o nascimento do chefe pela cadeia
	/// (`SagaComOChefeNoMundo`), o nocaute, o `UsarHabilidade` dos dois verbos, o dreno dos mortos e o `MonitorarElos` --, com um Majin e um
	/// bio-androide de bancada a um tile do chefe (o forjador e o da `--buuteste`). Os contra-exemplos: a ULTIMA forma, o corpo de saga que NAO
	/// e da cadeia e o chefe de um degrau so continuam se absorvendo.
	/// </summary>
	private void OChefeComFormaPorVirNaoSeAbsorve()
	{
		GD.Print("[chefes] -- Q) o chefe da cadeia com forma por vir nao se absorve (dono, 2026-11-13, o pedido 232k) --");
		var forjados = new List<ServerPlayer>();
		int obrasAntes = _noChao.Count;
		List<string> Absorver(ServerPlayer quem)
		{
			_prontoAbsorver.Remove(quem.Id);   // os 2 s entre um aperto e outro: a bancada nao espera o relogio
			quem.Ficha.majin_digestao_ate = 0;   // (2026-12-09, o pedido 343) e a digestao do NPC
			return Ouvir(() => UsarHabilidade(quem, "absorver"));
		}
		// O CHEFE CAIDO NESTE DEGRAU: fora de qualquer cena, inteiro, e nocauteado pelo nocaute de producao
		void Derrubar(ServerPlayer chefe, int degrau)
		{
			chefe.Papel!.Estagio = degrau;
			EntrarNoDegrau(chefe, cura: 0, anunciar: false);
			chefe.CenaSegundos = 0;
			chefe.Combate.Curar();
			chefe.Combate.Nocautear(600);
		}
		// A CENA: o elo em curso com o chefe pelo nascimento de PRODUCAO da cadeia, no chao e caido no degrau pedido; um Majin (com o verbo no
		// livro) um tile a leste dele e um bio-androide um tile a oeste
		(ServerPlayer Chefe, ServerPlayer Majin, ServerPlayer Bio)? Cena(string eloId, string molde, int degrau)
		{
			SagasLimpas();
			(_, _, EstadoDoChefe ec) = SagaComOChefeNoMundo(eloId, molde);
			if (!_players.TryGetValue(ec.Corpo, out ServerPlayer? chefe) || chefe.Papel == null) return null;
			chefe.Voando = false;
			chefe.Altitude = 0;
			Derrubar(chefe, degrau);
			ServerPlayer majin = ForjarAoLadoDe($"bancada: o Majin ({molde})", "Majin", chefe, 1, forjados);
			majin.Livro.Dar(AbsorcaoMajin.Skill);
			ServerPlayer bio = ForjarAoLadoDe($"bancada: o bio-androide ({molde})", Jandirus.Core.Races.BioAndroids.Raca, chefe, -1, forjados);
			return (chefe, majin, bio);
		}
		bool NoMundo(ServerPlayer corpo) => _players.ContainsKey(corpo.Id) && !corpo.Ficha.dead && !corpo.SumiuAbsorvido && !_npcsPraTirar.Contains(corpo);
		string Recusa(ServerPlayer chefe) => string.Format(Sagas.RecusaDaAbsorcaoDoChefe, NomeVisivel(chefe));
		const string Recusou = "não se deixa absorver";
		try
		{
			// ============================ O FREEZA DE NAMEK ============================
			EloDaSaga? namek = Array.Find(_cadeia, e => e.Chefes.Any(ch => ch.Molde == "freeza_namek"));
			if (namek == null || Cena(namek.Id, "freeza_namek", 0) is not { } f)
			{ AfirmarCh("(montagem) a cadeia poe o Freeza de Namek no mundo, na forma 1, nocauteado", false); return; }
			int formas = f.Chefe.Papel!.Molde.Estagios.Length;

			List<string> majinF1 = Absorver(f.Majin);
			AfirmarCh("Q1. (o pedido 232k) **O MAJIN NAO ABSORVE O FREEZA DE NAMEK ANTES DA ULTIMA FORMA** (o dono: *\"Sim, estender\"*): o Freeza da "
					  + $"cadeia nocauteado na forma 1 de {formas}, um Majin a um tile dele aperta o Absorver -- ouve a recusa com o nome dele, nao ganha "
					  + "poder, e o Freeza continua no mundo, vivo",
					  f.Chefe.Ficha.KO && f.Chefe.Papel.Proximo != null && Disse(majinF1, Recusa(f.Chefe)) && NoMundo(f.Chefe)
					  && f.Majin.Ficha.majin_absorb_bp == 0,
					  $"caido {f.Chefe.Ficha.KO}, forma {f.Chefe.Papel.Estagio + 1}; no mundo {NoMundo(f.Chefe)}; poder emprestado "
					  + $"{f.Majin.Ficha.majin_absorb_bp:N0}; ouviu: {Ultimos(majinF1)}");

			List<string> bioF1 = Absorver(f.Bio);
			bool abriuF1 = _execucoesDoBio.Remove(f.Bio.Id);
			MonitorarElos();
			AfirmarCh("Q1b. **NEM O BIO-ANDROIDE O BEBE**: a um tile do mesmo Freeza caido, o Absorver do bio-androide ouve a mesma recusa, a execucao de "
					  + "cinco segundos nem abre -- e a saga de Namek continua em curso, com o Freeza no mundo",
					  Disse(bioF1, Recusa(f.Chefe)) && !abriuF1 && f.Bio.Ficha.AbsorbBP == 0 && NoMundo(f.Chefe)
					  && _sagas.Do(namek.Id) is { Fase: FaseDaSaga.EmCurso },
					  $"execucao aberta {abriuF1}; no mundo {NoMundo(f.Chefe)}; elo {_sagas.Do(namek.Id)?.Fase}; ouviu: {Ultimos(bioF1)}");

			Derrubar(f.Chefe, formas - 2);
			List<string> majinF4 = Absorver(f.Majin), bioF4 = Absorver(f.Bio);
			bool abriuF4 = _execucoesDoBio.Remove(f.Bio.Id);
			AfirmarCh($"Q2. **...NEM NA FORMA {formas - 1} DE {formas}** (a ultima que ainda tem forma por vir): os dois verbos ouvem a recusa, e o Freeza "
					  + "continua no mundo",
					  f.Chefe.Papel.Estagio == formas - 2 && f.Chefe.Ficha.KO && Disse(majinF4, Recusa(f.Chefe)) && Disse(bioF4, Recusa(f.Chefe))
					  && !abriuF4 && NoMundo(f.Chefe) && f.Majin.Ficha.majin_absorb_bp == 0,
					  $"forma {f.Chefe.Papel.Estagio + 1}, caido {f.Chefe.Ficha.KO}; execucao aberta {abriuF4}; no mundo {NoMundo(f.Chefe)}; o Majin ouviu: "
					  + $"{Ultimos(majinF4)} / o bio ouviu: {Ultimos(bioF4)}");

			Derrubar(f.Chefe, formas - 1);
			f.Majin.Ficha.BP = Math.Max(f.Majin.Ficha.BP, f.Chefe.Ficha.BP / 2);   // (2026-12-09, o pedido 343) dentro do teto de 3x: o crivo medido aqui e o da cadeia
			List<string> majinFim = Absorver(f.Majin);
			bool freezaAbsorvido = f.Chefe.Ficha.dead && f.Chefe.SumiuAbsorvido && f.Majin.Ficha.majin_absorb_bp > 0;
			TirarOsNpcsMortos();   // a ordem de producao: o absorvido sai no dreno do tique de combate, antes de a cadeia olhar pra ele
			MonitorarElos();
			AfirmarCh("Q3. (contra-exemplo) **NA FORMA FINAL O FREEZA SE ABSORVE, E A SAGA ACABA NELE**: sem forma por vir, nocauteado, ele e absorvido "
					  + "pelo Majin sem recusa, sai do mundo sem cadaver -- e o elo de Namek fecha vencido",
					  f.Chefe.Papel.Proximo == null && freezaAbsorvido && !Disse(majinFim, Recusou) && !_players.ContainsKey(f.Chefe.Id)
					  && _sagas.Do(namek.Id) is { Fase: FaseDaSaga.Vencida },
					  $"forma {f.Chefe.Papel.Estagio + 1} de {formas}; absorvido {freezaAbsorvido}; fora do mundo {!_players.ContainsKey(f.Chefe.Id)}; elo "
					  + $"{_sagas.Do(namek.Id)?.Fase}; ouviu: {Ultimos(majinFim)}");

			// ============================ O CELL ============================
			if (Cena("cell", "cell", 0) is not { } c) { AfirmarCh("(montagem) a cadeia poe o Cell no mundo, imperfeito, nocauteado", false); return; }
			int formasDoCell = c.Chefe.Papel!.Molde.Estagios.Length;

			List<string> majinC1 = Absorver(c.Majin);
			AfirmarCh("Q4. **O MAJIN NAO ABSORVE O CELL DA SAGA ANTES DA ULTIMA FORMA**: o Cell da cadeia nocauteado na forma imperfeita (a 1 de "
					  + $"{formasDoCell}), um Majin a um tile dele aperta o Absorver -- ouve a recusa com o nome dele, nao ganha poder, e o Cell continua no "
					  + "mundo, vivo",
					  c.Chefe.Ficha.KO && c.Chefe.Papel.Proximo != null && Disse(majinC1, Recusa(c.Chefe)) && NoMundo(c.Chefe)
					  && c.Majin.Ficha.majin_absorb_bp == 0,
					  $"caido {c.Chefe.Ficha.KO}, forma {c.Chefe.Papel.Estagio + 1}; no mundo {NoMundo(c.Chefe)}; poder emprestado "
					  + $"{c.Majin.Ficha.majin_absorb_bp:N0}; ouviu: {Ultimos(majinC1)}");

			List<string> bioC1 = Absorver(c.Bio);
			bool abriuC1 = _execucoesDoBio.Remove(c.Bio.Id);
			AfirmarCh("Q4b. **NEM O BIO-ANDROIDE O BEBE**: a um tile do mesmo Cell caido, o Absorver do bio-androide ouve a mesma recusa, e a execucao nem "
					  + "abre",
					  Disse(bioC1, Recusa(c.Chefe)) && !abriuC1 && c.Bio.Ficha.AbsorbBP == 0 && NoMundo(c.Chefe),
					  $"execucao aberta {abriuC1}; no mundo {NoMundo(c.Chefe)}; ouviu: {Ultimos(bioC1)}");

			Derrubar(c.Chefe, formasDoCell - 2);
			List<string> majinC3 = Absorver(c.Majin), bioC3 = Absorver(c.Bio);
			bool abriuC3 = _execucoesDoBio.Remove(c.Bio.Id);
			AfirmarCh($"Q5. **...NEM NA FORMA PERFEITA** (a {formasDoCell - 1} de {formasDoCell}, de onde ele volta Super Perfeito): os dois verbos ouvem a "
					  + "recusa, e o Cell continua no mundo",
					  c.Chefe.Papel.Estagio == formasDoCell - 2 && c.Chefe.Ficha.KO && Disse(majinC3, Recusa(c.Chefe)) && Disse(bioC3, Recusa(c.Chefe))
					  && !abriuC3 && NoMundo(c.Chefe) && c.Majin.Ficha.majin_absorb_bp == 0,
					  $"forma {c.Chefe.Papel.Estagio + 1}, caido {c.Chefe.Ficha.KO}; execucao aberta {abriuC3}; no mundo {NoMundo(c.Chefe)}; o Majin ouviu: "
					  + $"{Ultimos(majinC3)} / o bio ouviu: {Ultimos(bioC3)}");

			Derrubar(c.Chefe, formasDoCell - 1);
			c.Majin.Ficha.BP = Math.Max(c.Majin.Ficha.BP, c.Chefe.Ficha.BP / 2);   // (2026-12-09, o pedido 343) dentro do teto de 3x: o crivo medido aqui e o da cadeia
			List<string> majinCFim = Absorver(c.Majin);
			bool cellAbsorvido = c.Chefe.Ficha.dead && c.Chefe.SumiuAbsorvido && c.Majin.Ficha.majin_absorb_bp > 0;
			_npcsPraTirar.Remove(c.Chefe);
			AfirmarCh("Q6. (contra-exemplo) **NA ULTIMA FORMA O CRIVO DEIXA PASSAR**: o Cell da cadeia na forma Super Perfeita (sem forma por vir), "
					  + "nocauteado, e absorvido pelo Majin sem recusa -- a regra que o dono aprovou e \"antes da ultima forma\"",
					  c.Chefe.Papel.Proximo == null && cellAbsorvido && !Disse(majinCFim, Recusou),
					  $"forma {c.Chefe.Papel.Estagio + 1} de {formasDoCell}; absorvido {cellAbsorvido} (morto {c.Chefe.Ficha.dead}); ouviu: {Ultimos(majinCFim)}");

			// ============================ FORA DA CADEIA, E O CHEFE DE UM DEGRAU SO ============================
			// O RADITZ PRIMEIRO, pela cadeia: com o elo dele EM CURSO e ele no mundo, o Freeza de fora da cadeia (a Q7) e medido contra o crivo
			// inteiro -- o corpo tem de ser O chefe registrado no elo, e nao basta haver um chefe no mundo
			if (Cena("raditz", "raditz", 0) is not { } r) { AfirmarCh("(montagem) a cadeia poe o Raditz no mundo, nocauteado", false); return; }
			bool cadeiaEmCurso = _sagas.Do("raditz") is { Fase: FaseDaSaga.EmCurso } && NoMundo(r.Chefe);
			ServerPlayer? solto = ChefeCaidoNoDegrau("freeza_namek", 0, 9_760);
			bool soltoDeSaga = false, soltoRecusado = true, soltoAbsorvido = false;
			List<string> majinSolto = [];
			if (solto?.Papel != null)
			{
				soltoDeSaga = solto.Papel.DaSaga && solto.Papel.Proximo != null && solto.Ficha.KO;
				soltoRecusado = ChefeQueNaoSeAbsorve(solto);
				ServerPlayer majinS = ForjarAoLadoDe("bancada: o Majin (o Freeza fora da cadeia)", "Majin", solto, 1, forjados);
				majinS.Livro.Dar(AbsorcaoMajin.Skill);
				majinS.Ficha.BP = Math.Max(majinS.Ficha.BP, solto.Ficha.BP / 2);   // (2026-12-09, o pedido 343) dentro do teto de 3x: o crivo medido aqui e o da cadeia
				majinSolto = Absorver(majinS);
				soltoAbsorvido = solto.Ficha.dead && solto.SumiuAbsorvido && majinS.Ficha.majin_absorb_bp > 0;
				_npcsPraTirar.Remove(solto);
				if (_players.ContainsKey(solto.Id)) RemoverNpc(solto);
			}
			AfirmarCh("Q7. (contra-exemplo) **A REGRA E DA CADEIA, E NAO DO CORPO DE SAGA**: um Freeza de Namek de saga que NAO e o chefe da cadeia (como o "
					  + "que volta no Inferno e o vilao solto), na forma 1, nocauteado, com um elo da cadeia em curso e o chefe dele no mundo -- o Majin o "
					  + "absorve, sem recusa nenhuma",
					  cadeiaEmCurso && solto != null && soltoDeSaga && !soltoRecusado && soltoAbsorvido && !Disse(majinSolto, Recusou),
					  $"um elo em curso com o chefe no mundo {cadeiaEmCurso}; nasceu {solto != null}; corpo de saga com forma por vir, caido {soltoDeSaga}; o crivo o recusa {soltoRecusado}; absorvido "
					  + $"{soltoAbsorvido}; ouviu: {Ultimos(majinSolto)}");

			r.Majin.Ficha.BP = Math.Max(r.Majin.Ficha.BP, r.Chefe.Ficha.BP / 2);   // (2026-12-09, o pedido 343) dentro do teto de 3x: o crivo medido aqui e o da cadeia
			List<string> majinR = Absorver(r.Majin);
			bool raditzAbsorvido = r.Chefe.Ficha.dead && r.Chefe.SumiuAbsorvido && r.Majin.Ficha.majin_absorb_bp > 0;
			_npcsPraTirar.Remove(r.Chefe);
			AfirmarCh("Q8. (contra-exemplo) **O CHEFE DE UM DEGRAU SO SE ABSORVE COMO SEMPRE**: o Raditz da cadeia (sem forma por vir), nocauteado -- o "
					  + "Majin o absorve, sem recusa nenhuma",
					  r.Chefe.Papel!.Proximo == null && r.Chefe.Papel.Molde.Estagios.Length == 1 && raditzAbsorvido && !Disse(majinR, Recusou),
					  $"degraus {r.Chefe.Papel.Molde.Estagios.Length}; absorvido {raditzAbsorvido} (morto {r.Chefe.Ficha.dead}); ouviu: {Ultimos(majinR)}");
		}
		finally
		{
			foreach (ServerPlayer x in forjados)
			{
				_execucoesDoBio.Remove(x.Id);
				_prontoAbsorver.Remove(x.Id);
				CuspirTodosDoMajin(x.Id, "");
				if (_players.ContainsKey(x.Id)) { _players.Remove(x.Id); ZoneList(x.Zone.Hash).Remove(x); }
			}
			foreach (ServerPlayer chefe in ChefesNoMundo()) { _npcsPraTirar.Remove(chefe); RemoverNpc(chefe); }
			SagasLimpas();
			// A POD DO RADITZ (e os registros dela) SAI DO CHAO: e mobilia do mapa -- nao iria pro disco, mas ficaria no mundo ate o reinicio
			_observadoresDaSaga.Clear();
			_cenasDePodNaFila.Clear();
			_podsDosChefes.Clear();
			_podDoChefe.Clear();
			_esperaNaFila.Clear();
			_ladoDaFila.Clear();
			if (_noChao.Count > obrasAntes)
			{
				var zonas = _noChao.Skip(obrasAntes).Select(o => o.Zona).Distinct().ToList();
				_noChao.RemoveRange(obrasAntes, _noChao.Count - obrasAntes);
				foreach (ZoneKey z in zonas) { AplicarColisaoDasObras(z); MandarObras(z); }
			}
		}
	}
}
