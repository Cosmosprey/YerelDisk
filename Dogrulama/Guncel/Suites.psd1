@{
    Suites = @(
        @{ Name='AccountingOracle'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=84; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='SelectedRefresh'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=76; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='SelectedRefreshUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=58; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='RefreshExecution'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=45; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='RefreshExecutionNative'; Group='Native'; Assembly='YerelDisk.Application.Tests'; MinimumPass=20; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@('HardLink','Junction','Streams') }
        @{ Name='RefreshPlanner'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=52; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='RefreshPlannerNative'; Group='Native'; Assembly='YerelDisk.Application.Tests'; MinimumPass=13; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@('HardLink','Junction') }
        @{ Name='RefreshIndex'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=56; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='RefreshIndexNative'; Group='Native'; Assembly='YerelDisk.Application.Tests'; MinimumPass=20; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@('HardLink','Junction','Streams') }
        @{ Name='Remeasure'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=85; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='RemeasureUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=39; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ScanProfiles'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=77; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ScanProfilesUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=42; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='Appearance'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=35; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='AppearanceNative'; Group='Native'; Assembly='YerelDisk.Application.Tests'; MinimumPass=9; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@('Junction','Acl') }
        @{ Name='ScanProfilesNative'; Group='Native'; Assembly='YerelDisk.Application.Tests'; MinimumPass=14; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@('Junction','Acl') }
        @{ Name='Population'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=41; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='PopulationUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=22; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='PopulationNative'; Group='Native'; Assembly='YerelDisk.Application.Tests'; MinimumPass=10; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@('HardLink','Junction','Streams') }
        @{ Name='CompactMeasurements'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=39; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='Comparison'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=106; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ComparisonUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=136; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='Inventory'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=63; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='InventoryUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=27; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='Filtering'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=31; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='FilteringUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=27; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ClassificationCorpus'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=44; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='OtherAreas'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=40; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='OtherAreasUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=30; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ReviewGuidance'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=31; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ReviewTable'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=58; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ReviewMetadata'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=55; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ReviewMetadataUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=26; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ReviewMetadataNative'; Group='Native'; Assembly='YerelDisk.Application.Tests'; MinimumPass=6; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@('HardLink','Junction','Acl') }
        @{ Name='Distribution'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=45; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='DistributionUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=28; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='Treemap'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=24; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='TreemapUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=28; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='NavigationUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=50; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='PlacementUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=168; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='Exclusions'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=61; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ExportUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=43; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ScreenReaderUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=37; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='AppearanceUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=14; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ExclusionsUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=82; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ExclusionsNative'; Group='Native'; Assembly='YerelDisk.Application.Tests'; MinimumPass=9; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@('HardLink','Junction','Acl') }
        @{ Name='Application'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=96; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='Summary'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=41; ResultKind='Directory'; Success='^SUMMARY CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='FileIdentity'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=62; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='IdentityCapacity'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=10; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='Review'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=140; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='ReviewUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=19; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='SummaryUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=42; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='Localization'; Group='Normal'; Assembly='YerelDisk.Application.Tests'; MinimumPass=33; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='LocalizationUi'; Group='Normal'; Assembly='YerelDisk.Wpf.Tests'; MinimumPass=39; ResultKind='Directory'; Success='^ALL CHECKS PASSED \(\d+\)$'; Capabilities=@() }
        @{ Name='Movement'; Group='Native'; Assembly='YerelDisk.Application.Tests'; MinimumPass=20; ResultKind='Directory'; Success='^RESULT PASS=\d+; Failures=0$'; Capabilities=@('HardLink') }
        @{ Name='Recovery'; Group='Native'; Assembly='YerelDisk.Application.Tests'; MinimumPass=112; ResultKind='Directory'; Success='^RESULT PASS=\d+; Failures=0$'; Capabilities=@('HardLink','Junction','Acl') }
        @{ Name='Regression'; Group='Native'; Assembly='YerelDisk.Native.Regression'; MinimumPass=17; ResultKind='CoreAndLog'; Success='^Failures=0$'; Capabilities=@('HardLink','Junction','Streams') }
        @{ Name='Errors'; Group='Native'; Assembly='YerelDisk.Native.Errors'; MinimumPass=12; ResultKind='CoreLogAndFixtures'; Success='^Failures=0$'; Capabilities=@('Acl') }
    )
}
