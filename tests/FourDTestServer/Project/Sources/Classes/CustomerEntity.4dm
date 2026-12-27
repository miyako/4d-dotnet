Class extends Entity

exposed Function addPoints($delta : Real) : Object
	This.points := This.points + $delta
	This.save()
	return New object("ok"; True; "id"; This.ID; "points"; This.points)
End function
