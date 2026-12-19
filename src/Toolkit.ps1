param([ValidateSet('menu','all','restore','zh','camera','hair','follow','status')][string]$Action='menu')
$ErrorActionPreference='Stop'
$tool=Split-Path -Parent $PSScriptRoot
$root=Split-Path -Parent $tool
if(Test-Path -LiteralPath "$tool\TombRaider.exe"){$root=$tool}
$local=Join-Path $root 'TR2013-Local'
$reg='HKCU:\Software\Crystal Dynamics\Tomb Raider'
$names=@('TextLanguage','EnableMotionBlur','HairQuality')
$keys=@($reg,"$reg\Graphics","$reg\Graphics")
$legacy=Join-Path $root 'TR2013-Backup\TR2013-language.zip'
$expected=@{
    'TR2013.Camera.asi'='C03B56A3EC173D23ED812D1391301919CE50AAFB353ADFC744859591A0C821BA'
    'wininet.dll'='7212BAAB459E5BD9B648F03AFA11D29869A71D8A1578E679F7479CA0BCBD83FA'
    'TR2013.Camera.ini'='A847C94AD5EDB916898F0A97A118258AEC8C7E0B483BFF7577B5D2BA82AC359B'
}
$files=@('TR2013.Camera.ini','TR2013.Camera.asi','wininet.dll')
function Get-Digest($Path){
    if(Test-Path -LiteralPath $Path){return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash}
    return ''
}
function Assert-Idle {
    if(Get-Process TombRaider -ErrorAction SilentlyContinue){throw '请先退出游戏和启动器。'}
}
function Get-Preferences {
    $result=@{}
    foreach($i in 0..2){
        $key=Get-Item -LiteralPath $keys[$i] -ErrorAction SilentlyContinue
        $v=$null
        if($key){
            $v=$key.GetValue($names[$i])
            if($null -ne $v -and $key.GetValueKind($names[$i]) -ne 'DWord'){throw '无法识别原设置类型。'}
        }
        $result[$names[$i]]=$v
    }
    return [PSCustomObject]$result
}
function Set-Preference($Index,$Value){
    $k=$keys[$Index];$n=$names[$Index]
    if($null -eq $Value){
        if((Test-Path -LiteralPath $k) -and $null -ne (Get-Item -LiteralPath $k).GetValue($n)){
            Remove-ItemProperty -LiteralPath $k -Name $n
        }
    }else{
        if(!(Test-Path -LiteralPath $k)){New-Item -Path $k -Force | Out-Null}
        New-ItemProperty -LiteralPath $k -Name $n -Value ([int]$Value) -PropertyType DWord -Force | Out-Null
    }
}
function Save-Json($Value,$Path){
    $tmp="$Path.$([Guid]::NewGuid().ToString('N'))"
    [IO.File]::WriteAllText($tmp,($Value | ConvertTo-Json),[Text.Encoding]::UTF8)
    if(Test-Path -LiteralPath $Path){[IO.File]::Replace($tmp,$Path,"$Path.previous")}
    else{[IO.File]::Move($tmp,$Path)}
}
function Assert-Camera {
    foreach($name in $files){
        $src=Join-Path "$tool\bin" $name
        if((Get-Digest $src) -ne $expected[$name]){throw "工具包缺失或损坏，请重新解压。$name"}
        $dst=Join-Path $root $name
        if(Test-Path -LiteralPath $dst){
            if((Get-Item -LiteralPath $dst).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "不覆盖链接。$name"}
            if((Get-Digest $dst) -ne $expected[$name]){
                if($name -eq 'TR2013.Camera.ini' -and ($state.camera -or $legacy) -and (Get-Content -LiteralPath $dst -TotalCount 1) -eq '[Camera]'){continue}
                throw "检测到其他模组或自定义文件，已保留。$name"
            }
        }
    }
}
function Update-Camera($Enabled,$Free,$JustFollow){
    $ini=Join-Path $root 'TR2013.Camera.ini'
    if(!$Enabled){
        foreach($name in $files){
            $dst=Join-Path $root $name
            if(Test-Path -LiteralPath $dst){
                if($name -eq 'wininet.dll' -and $original.KeepLoader){continue}
                [IO.File]::Delete($dst)
            }
        }
        return
    }
    $inputPath=Join-Path $tool 'bin\TR2013.Camera.ini'
    if($JustFollow){$inputPath=$ini}
    $lines=Get-Content -LiteralPath $inputPath
    foreach($key in @('DisableHorizontalFollow','DisableVerticalFollow')){
        $lines=$lines -replace "^$key=.*$",("$key="+[int]$Free)
    }
    if(!$JustFollow -and $Free){
        [IO.File]::Copy($inputPath,$ini,$true)
    }else{
        [IO.File]::WriteAllLines($ini,[string[]]$lines,[Text.Encoding]::ASCII)
    }
    foreach($name in $files[1..2]){
        $dst=Join-Path $root $name
        if(!(Test-Path -LiteralPath $dst)){[IO.File]::Copy("$tool\bin\$name",$dst)}
    }
}
function Set-Toolkit($Choice){
    Assert-Idle
    $all=$Choice -in 'all','restore'
    $on=$Choice -eq 'all'
    $zh=$all -or $Choice -eq 'zh'
    $camera=$all -or $Choice -in 'camera','follow'
    $hair=$all -or $Choice -eq 'hair'
    $next=$state.PSObject.Copy()
    if($all){$next.zh=$on;$next.camera=$on;$next.hair=$on;$next.follow=$on}
    elseif($Choice -eq 'camera'){$next.camera=!$state.camera;$next.follow=$next.camera}
    elseif($Choice -eq 'follow'){
        if(!$state.camera){throw '请先开启镜头优化。'}
        $next.follow=!$state.follow
    }else{$next.$Choice=!$state.$Choice}
    $snapshot=Get-Preferences
    $previous=@{}
    if($camera){
        Assert-Camera
        foreach($name in $files){
            if(Test-Path -LiteralPath "$root\$name"){$previous[$name]=[IO.File]::ReadAllBytes("$root\$name")}
        }
    }
    $patch=$null
    $started=$false
    try{
        if($zh){
            Write-Host '正在校验中文资源，请稍候，期间不要启动游戏或关闭窗口。'
            if(!('TrChinese' -as [type])){
                Add-Type -Path "$PSScriptRoot\Chinese.cs","$PSScriptRoot\Font.cs" -ReferencedAssemblies System.Drawing,System.IO.Compression,System.IO.Compression.FileSystem,System,System.Core
            }
            $patch=New-Object TrChinese
            $patch.Prepare($root,"$tool\data",$local,$legacy)
        }
        Assert-Idle
        if($camera){Assert-Camera}
        $started=$true
        if($zh){
            $patch.Apply($next.zh)
            $v=if($next.zh){15}else{$original.TextLanguage}
            Set-Preference 0 $v
        }
        if($camera){
            Update-Camera $next.camera $next.follow ($Choice -eq 'follow')
            if($Choice -ne 'follow'){
                $v=if($next.camera){0}else{$original.EnableMotionBlur}
                Set-Preference 1 $v
            }
        }
        if($hair){
            $v=if($next.hair){0}else{$original.HairQuality}
            Set-Preference 2 $v
        }
        Save-Json $next "$local\state.json"
        $script:state=$next
        Write-Host '已完成。' -ForegroundColor Green
    }catch{
        $cause=$_.Exception.GetBaseException().Message
        if($started){
            if($patch){$patch.Undo()}
            if($camera){
                foreach($name in $files){
                    if($previous.ContainsKey($name)){[IO.File]::WriteAllBytes("$root\$name",$previous[$name])}
                    elseif(Test-Path -LiteralPath "$root\$name"){[IO.File]::Delete("$root\$name")}
                }
            }
            foreach($i in 0..2){Set-Preference $i $snapshot.($names[$i])}
        }
        throw $cause
    }finally{if($patch){$patch.Dispose()}}
}
function Show-Menu {
    $switch=@('关','开')
    Write-Host ''
    Write-Host '  古墓丽影 2013   |   Steam 838' -ForegroundColor Cyan
    Write-Host "  1  简体中文   [$($switch[[int]$state.zh])]  界面和字幕"
    Write-Host "  2  镜头优化   [$($switch[[int]$state.camera])]  去晃动和动态模糊，视野 +10%"
    Write-Host "  3  性能优化   [$($switch[[int]$state.hair])]  使用普通头发"
    Write-Host "  4  自动跟随   [$($switch[[int](!$state.follow)])]  行走时镜头自动转向"
    Write-Host '  A  全部开启    R  全部还原    0  退出'
}
$lock=$null
try{
    Assert-Idle
    if(!(Test-Path -LiteralPath "$root\TombRaider.exe")){throw '请把工具文件夹放在 TombRaider.exe 所在的目录中。'}
    if((Get-Digest "$root\TombRaider.exe") -ne 'F36B8DD2BD74D48C14BF910AD9BD4AC9F4024433523FFC7E46D5C85C3DD618F5'){throw '当前仅支持 Steam 838 原版程序。'}
    if((Get-Digest $legacy) -ne '1D4B77A22A9CA8D05A12C47C9AEE55DB3A23604A5C1F7D305AA5D4C2C08BBB27'){$legacy=''}
    [IO.Directory]::CreateDirectory($local) | Out-Null
    if((Get-Item -LiteralPath $local).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '备份目录不能是链接。'}
    $lock=[IO.File]::Open("$local\tool.lock",'OpenOrCreate','ReadWrite','None')
    $first=!(Test-Path -LiteralPath "$local\state.json")
    $state=[PSCustomObject]@{zh=$false;camera=$false;hair=$false;follow=$false}
    if(!$first){$state=Get-Content -LiteralPath "$local\state.json" -Raw | ConvertFrom-Json}
    if(!(Test-Path -LiteralPath "$local\original.json")){
        if(!$first){throw '原设置备份丢失，请先恢复 TR2013-Local。'}
        $saved=Get-Preferences
        if($legacy -and (Test-Path -LiteralPath "$root\TR2013-Backup\original.reg")){
            $old=Get-Content -LiteralPath "$root\TR2013-Backup\original.reg" -Raw
            foreach($n in $names){
                if($old -match ('(?m)^"'+$n+'"=dword:([0-9a-fA-F]{8})')){$saved.$n=[Convert]::ToInt32($Matches[1],16)}
            }
        }
        $keep=(!$legacy -and (Get-Digest "$root\wininet.dll") -eq $expected['wininet.dll'])
        $saved | Add-Member -NotePropertyName KeepLoader -NotePropertyValue $keep
        Save-Json $saved "$local\original.json"
    }
    $original=Get-Content -LiteralPath "$local\original.json" -Raw | ConvertFrom-Json
    foreach($n in $names){if(!$original.PSObject.Properties[$n]){throw '原设置备份不完整。'}}
    if($Action -eq 'status'){Show-Menu;return}
    if($Action -ne 'menu'){Set-Toolkit $Action;Show-Menu;return}
    if($first){
        Write-Host '首次启动，已保存原设置，正在开启全部优化。'
        try{Set-Toolkit 'all'}catch{Write-Host $_.Exception.Message -ForegroundColor Yellow}
    }
    $options=@{'1'='zh';'2'='camera';'3'='hair';'4'='follow';'a'='all';'r'='restore'}
    while($true){
        Show-Menu
        $key=Read-Host '输入选项后按回车'
        if(!$key -or $key -eq '0'){break}
        if($options.ContainsKey($key)){
            try{Set-Toolkit $options[$key]}catch{Write-Host $_.Exception.Message -ForegroundColor Yellow}
        }
    }
}catch{Write-Host $_.Exception.GetBaseException().Message -ForegroundColor Red;exit 1}
finally{if($lock){$lock.Dispose()}}
